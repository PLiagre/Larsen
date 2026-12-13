using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le geste du héros jugé à sa pression, sur l'horloge du morceau : un coup sur le temps porte le bonus des réglages
    // du temps, un geste hors du temps part et garde tout son effet. L'horloge audio est posée là où le test la veut,
    // pile sur un temps ou à un demi-temps, et n'avance que quand il la déplace. Le héros, le mannequin et le morceau
    // sont posés loin de l'arène et détruits après chaque test. Tous les chiffres viennent des réglages livrés.
    public class GesteSurLeTempsTests
    {
        static readonly Vector3 AILLEURS = new Vector3(-300, 0, 300);
        // Le temps du morceau où les gestes se jouent : assez loin du départ pour que rien ne tombe avant.
        const int TEMPS_VISE = 8;
        // Le pas que le test donne au héros jusqu'au coup : une fraction de la durée du coup.
        const int PAS_PAR_COUP = 5;
        const int PAS_MAX = 400;

        // Une horloge audio arrêtée, que le test pose où il veut.
        sealed class SourceAudioPosee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence { get; }
            public SourceAudioPosee(int frequence) { Frequence = frequence; }
        }

        ReglagesDuHeros reglages;
        ReglagesDuTemps temps;
        ControleDuHeros controle;
        Mannequin mannequin;
        HorlogeDuMorceau horloge;
        SourceAudioPosee source;
        PreferencesDuTemps preferences;
        readonly List<GameObject> poses = new List<GameObject>();
        readonly List<GesteDuHeros> gestes = new List<GesteDuHeros>();

        float Pas => reglages.suiteDeLAttaque[0].coup / PAS_PAR_COUP;
        double DureeDUnTemps => 60.0 / temps.tempo;

        [SetUp]
        public void Preparer()
        {
            reglages = HerosTests.ReglageLivre();
            temps = HorlogeDuMorceauTests.ReglagesLivres();

            var objet = Poser(new GameObject("Héros d'essai"));
            controle = objet.AddComponent<ControleDuHeros>();
            controle.reglages = reglages;
            controle.Placer(AILLEURS + Vector3.up);
            controle.UnGesteEstJuge += gestes.Add;

            var corps = Poser(GameObject.CreatePrimitive(PrimitiveType.Cylinder));
            corps.name = "Mannequin d'essai";
            mannequin = corps.AddComponent<Mannequin>();
            Physics.SyncTransforms();
            // De centre à centre : à mi-chemin entre le contact des deux corps et le bout de la portée du coup.
            float distance = (controle.Corps.radius + mannequin.Rayon + reglages.suiteDeLAttaque[0].portee + mannequin.Rayon) / 2;
            corps.transform.position = controle.transform.position + Vector3.forward * distance;
            Physics.SyncTransforms();

            var morceau = Poser(new GameObject("Morceau d'essai", typeof(AudioSource)));
            horloge = morceau.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            preferences = new PreferencesDuTemps(temps, null);
            horloge.UtiliserLesPreferences(preferences);
            source = new SourceAudioPosee(48000) { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True);
            controle.horloge = horloge;
        }

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in poses)
                if (objet != null) Object.DestroyImmediate(objet);
            poses.Clear();
            gestes.Clear();
            Object.DestroyImmediate(reglages);
            Object.DestroyImmediate(temps);
        }

        GameObject Poser(GameObject objet)
        {
            poses.Add(objet);
            return objet;
        }

        // Pose l'horloge audio à `ecartMs` du temps visé.
        void PoserLHorloge(double ecartMs) =>
            source.TempsDsp = horloge.Depart + TEMPS_VISE * DureeDUnTemps + ecartMs / 1000;

        // Le demi-temps : le plus loin qu'un geste puisse être d'un temps.
        double DemiTempsMs => DureeDUnTemps * 1000 / 2;

        bool Attaquer()
        {
            var vers = mannequin.transform.position - controle.transform.position;
            return controle.Commander(ActionDuHeros.Attaque, new Vector2(vers.x, vers.z));
        }

        // Mène le héros jusqu'au coup qui touche le mannequin ; rend le nombre de pas qu'il a fallu.
        int JusquAuCoup()
        {
            int avant = mannequin.CoupsRecus;
            int pas = 0;
            while (mannequin.CoupsRecus == avant)
            {
                Assert.That(++pas, Is.LessThan(PAS_MAX), "le coup n'a pas touché le mannequin");
                controle.Avancer(Pas);
            }
            return pas;
        }

        float DegatsSurLeTemps => reglages.suiteDeLAttaque[0].degats * (1 + temps.bonusDeDegats);

        // Mène le héros jusqu'à être libre, puis laisse passer le délai de la suite : l'attaque suivante est le premier
        // coup, que ces tests comparent d'une pression à l'autre.
        void LaisserRetomberLaSuite()
        {
            for (int i = 0; i < PAS_MAX && controle.Automate.Etat != EtatDuHeros.Libre; i++) controle.Avancer(Pas);
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre));
            controle.Avancer(reglages.delaiDeLaSuite + Pas);
            Assert.That(controle.Automate.Arme.rang, Is.EqualTo(0), "la suite ne repart pas du premier coup après son délai");
        }

        [Test]
        public void UneAttaqueSurLeTempsPorteLeBonusDesReglages()
        {
            PoserLHorloge(0);
            Assert.That(Attaquer(), Is.True);
            JusquAuCoup();

            Assert.That(gestes, Has.Count.EqualTo(1));
            Assert.That(gestes[0].Juge, Is.True);
            Assert.That(gestes[0].SurLeTemps, Is.True);
            Assert.That(gestes[0].Jugement.Indice, Is.EqualTo(TEMPS_VISE));
            Assert.That(mannequin.DerniersDegats, Is.EqualTo(DegatsSurLeTemps).Within(1e-4));
            Assert.That(mannequin.DerniersDegats, Is.GreaterThan(reglages.suiteDeLAttaque[0].degats), "le bonus ajoute");
        }

        // La preuve de la fiche : hors du temps, rien n'est retiré. L'attaque part à la pression, touche au même pas
        // qu'une attaque sans morceau, et porte les dégâts du coup, entiers.
        [Test]
        public void UneAttaqueHorsDuTempsPartToucheEtGardeSesDegatsEntiers()
        {
            controle.horloge = null;
            Assert.That(Attaquer(), Is.True);
            int pasSansMorceau = JusquAuCoup();
            float degatsSansMorceau = mannequin.DerniersDegats;
            LaisserRetomberLaSuite();

            controle.horloge = horloge;
            PoserLHorloge(DemiTempsMs);
            Assert.That(Attaquer(), Is.True, "l'attaque hors du temps est refusée");
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Elan), "l'attaque hors du temps ne part pas à la pression");
            Assert.That(gestes[gestes.Count - 1].Juge, Is.True);
            Assert.That(gestes[gestes.Count - 1].SurLeTemps, Is.False);
            int pasHorsDuTemps = JusquAuCoup();

            Assert.That(pasHorsDuTemps, Is.EqualTo(pasSansMorceau), "le coup hors du temps arrive plus tard");
            Assert.That(mannequin.DerniersDegats, Is.EqualTo(reglages.suiteDeLAttaque[0].degats), "un dégât est retiré hors du temps");
            Assert.That(mannequin.DerniersDegats, Is.EqualTo(degatsSansMorceau));
            Assert.That(mannequin.CoupsRecus, Is.EqualTo(2));
        }

        [Test]
        public void UnDashHorsDuTempsPartEtParcourtToutSaDistance()
        {
            PoserLHorloge(DemiTempsMs);
            var depart = controle.transform.position;
            controle.Automate.Diriger(Vector2.left);
            Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True, "le dash hors du temps est refusé");
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Dash));
            Assert.That(gestes[0].Action, Is.EqualTo(ActionDuHeros.Dash));
            Assert.That(gestes[0].SurLeTemps, Is.False);
            controle.Automate.Diriger(Vector2.zero);

            for (int i = 0; i < PAS_MAX && controle.Automate.Etat == EtatDuHeros.Dash; i++) controle.Avancer(Pas);
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre));
            float parcouru = Vector3.Distance(depart, controle.transform.position);
            Assert.That(parcouru, Is.EqualTo(reglages.distanceDuDash).Within(controle.Corps.skinWidth), "le dash hors du temps est raccourci");
        }

        [Test]
        public void UnDashSurLeTempsEstJugeSurLeTemps()
        {
            PoserLHorloge(0);
            controle.Automate.Diriger(Vector2.left);
            Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True);
            Assert.That(gestes[0].SurLeTemps, Is.True);
        }

        [Test]
        public void UneParadeSurLeTempsRetientSonTemps()
        {
            PoserLHorloge(0);
            Assert.That(controle.Commander(ActionDuHeros.Parade), Is.True);
            Assert.That(gestes[0].Action, Is.EqualTo(ActionDuHeros.Parade));
            Assert.That(gestes[0].SurLeTemps, Is.True);
            Assert.That(controle.TempsDeLaDerniereParade, Is.EqualTo(TEMPS_VISE));
            Assert.That(controle.TempsDuDernierDash, Is.EqualTo(-1), "la parade a noté un dash");
        }

        // La parade hors du temps part à la pression et bloque toute sa durée, comme sans morceau : aucun malus.
        [Test]
        public void UneParadeHorsDuTempsPartEtBloqueToutSaDuree()
        {
            PoserLHorloge(DemiTempsMs);
            Assert.That(controle.Commander(ActionDuHeros.Parade), Is.True, "la parade hors du temps est refusée");
            Assert.That(gestes[0].Juge, Is.True);
            Assert.That(gestes[0].SurLeTemps, Is.False);
            Assert.That(controle.TempsDeLaDerniereParade, Is.EqualTo(-1));
            Assert.That(controle.Automate.Bloque, Is.True, "la parade hors du temps ne bloque pas");

            int pas = 0;
            while (controle.Automate.Bloque)
            {
                Assert.That(++pas, Is.LessThan(PAS_MAX), "la parade ne finit pas");
                controle.Avancer(Pas);
            }
            Assert.That(pas * Pas, Is.EqualTo(reglages.dureeDeLaParade).Within(Pas), "la parade hors du temps est abrégée");
        }

        [Test]
        public void UnDashRetientSonTempsSurLeTempsEtLOublieHorsDuTemps()
        {
            PoserLHorloge(0);
            Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True);
            Assert.That(controle.TempsDuDernierDash, Is.EqualTo(TEMPS_VISE));
            for (int i = 0; i < PAS_MAX && controle.Automate.Etat == EtatDuHeros.Dash; i++) controle.Avancer(Pas);
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre));

            PoserLHorloge(DemiTempsMs);
            Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True);
            Assert.That(controle.TempsDuDernierDash, Is.EqualTo(-1), "un dash hors du temps garde le temps du dash d'avant");
        }

        [Test]
        public void SansMorceauLaParadeNeRetientAucunTemps()
        {
            controle.horloge = null;
            Assert.That(controle.Commander(ActionDuHeros.Parade), Is.True);
            Assert.That(gestes[0].Juge, Is.False);
            Assert.That(controle.TempsDeLaDerniereParade, Is.EqualTo(-1));
            Assert.That(controle.Automate.Bloque, Is.True);
        }

        [Test]
        public void LeJugementSeFaitALaPressionPasALImpact()
        {
            PoserLHorloge(0);
            Assert.That(Attaquer(), Is.True);
            PoserLHorloge(DemiTempsMs);
            JusquAuCoup();
            Assert.That(mannequin.DerniersDegats, Is.EqualTo(DegatsSurLeTemps).Within(1e-4), "pressé sur le temps, touché à côté : le bonus reste");

            LaisserRetomberLaSuite();
            PoserLHorloge(DemiTempsMs);
            Assert.That(Attaquer(), Is.True);
            PoserLHorloge(DureeDUnTemps * 1000);
            JusquAuCoup();
            Assert.That(mannequin.DerniersDegats, Is.EqualTo(reglages.suiteDeLAttaque[0].degats), "pressé à côté, touché sur le temps suivant : pas de bonus");
        }

        [Test]
        public void UnBonusDoubleDansLesReglagesDoubleLeGain()
        {
            PoserLHorloge(0);
            Attaquer();
            JusquAuCoup();
            float gain = mannequin.DerniersDegats - reglages.suiteDeLAttaque[0].degats;
            LaisserRetomberLaSuite();

            temps.bonusDeDegats *= 2;
            Attaquer();
            JusquAuCoup();
            Assert.That(gain, Is.GreaterThan(0));
            Assert.That(mannequin.DerniersDegats - reglages.suiteDeLAttaque[0].degats, Is.EqualTo(2 * gain).Within(1e-4));
        }

        [Test]
        public void UnDecalageCalibreFaitPasserSurLeTempsUnGesteQuiEtaitACote()
        {
            // En retard d'une demi-fenêtre et demie : à côté sans décalage, au centre avec ce décalage.
            double retard = preferences.DemiFenetreMs * 1.5;
            Assert.That(retard, Is.LessThan(temps.decalageMax), "le décalage voulu dépasse ce que les réglages permettent");
            PoserLHorloge(retard);

            controle.Automate.Diriger(Vector2.left);
            controle.Commander(ActionDuHeros.Dash);
            Assert.That(gestes[0].SurLeTemps, Is.False);

            preferences.ReglerLeDecalage((float)retard);
            for (int i = 0; i < PAS_MAX && controle.Automate.Etat == EtatDuHeros.Dash; i++) controle.Avancer(Pas);
            controle.Commander(ActionDuHeros.Dash);
            Assert.That(gestes[1].SurLeTemps, Is.True);
            Assert.That(gestes[1].Jugement.EcartCorrigeMs, Is.EqualTo(0).Within(1e-3));
        }

        [Test]
        public void SansMorceauLeGesteNEstPasJugeEtGardeSonEffet()
        {
            controle.horloge = null;
            Assert.That(Attaquer(), Is.True);
            JusquAuCoup();
            Assert.That(gestes[0].Juge, Is.False);
            Assert.That(gestes[0].SurLeTemps, Is.False);
            Assert.That(mannequin.DerniersDegats, Is.EqualTo(reglages.suiteDeLAttaque[0].degats));
        }

        // Le morceau programmé n'a pas encore joué son premier échantillon (son délai de départ) : le geste n'est pas
        // jugé, et garde son effet normal. Jugé sur l'échantillon 0, il serait pile sur le temps 0.
        [Test]
        public void AvantLePremierEchantillonDuMorceauLeGesteNEstPasJuge()
        {
            source.TempsDsp = horloge.Depart - temps.delaiDuDepart / 2;
            Assert.That(horloge.Commence, Is.False);
            Assert.That(Attaquer(), Is.True);
            JusquAuCoup();

            Assert.That(gestes[0].Juge, Is.False, "un geste fait avant que la musique joue est jugé");
            Assert.That(gestes[0].SurLeTemps, Is.False);
            Assert.That(mannequin.DerniersDegats, Is.EqualTo(reglages.suiteDeLAttaque[0].degats));
        }

        // Une pression refusée ne s'annonce pas : elle est gardée, et ne s'annoncera, avec le jugement de sa pression, que
        // si elle part.
        [Test]
        public void UnePressionRefuseeNEstPasJugee()
        {
            PoserLHorloge(0);
            Assert.That(Attaquer(), Is.True);
            Assert.That(Attaquer(), Is.False, "une attaque pendant l'élan est refusée");
            Assert.That(controle.Appui.Garde, Is.True, "l'attaque refusée n'est pas gardée");
            Assert.That(gestes, Has.Count.EqualTo(1), "la pression refusée s'annonce");
        }
    }

    // Les préférences du joueur : bornées et sur un cran, enregistrées et relues, et les réglages de départ quand le
    // fichier manque ou ne se lit pas.
    public class PreferencesDuTempsTests
    {
        ReglagesDuTemps temps;
        string dossier;

        [SetUp]
        public void Preparer()
        {
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            dossier = Path.Combine(Path.GetTempPath(), "larsen-preferences-" + System.Guid.NewGuid().ToString("N"));
        }

        [TearDown]
        public void Ranger()
        {
            Object.DestroyImmediate(temps);
            if (Directory.Exists(dossier)) Directory.Delete(dossier, true);
        }

        string Chemin => Path.Combine(dossier, "temps.json");

        [Test]
        public void SansFichierLesPreferencesSontCellesDeDepart()
        {
            var p = PreferencesDuTemps.Lire(temps, Chemin);
            Assert.That(p.DemiFenetreMs, Is.EqualTo(temps.demiFenetreDeDepart));
            Assert.That(p.DecalageMs, Is.EqualTo(temps.decalageDeDepart));
            Assert.That(p.FichierLu, Is.False, "sans fichier, un fichier est dit lu");
        }

        // Le premier lancement s'ouvre sur la pause tant qu'aucun fichier n'est lu : seul un fichier trouvé et lu le dit.
        [Test]
        public void SeulUnFichierTrouveEtLuEstDitLu()
        {
            Assert.That(PreferencesDuTemps.Lire(temps, null).FichierLu, Is.False, "sans chemin, un fichier est dit lu");
            Assert.That(new PreferencesDuTemps(temps, Chemin).FichierLu, Is.False, "des préférences de départ sont dites lues");

            var p = new PreferencesDuTemps(temps, Chemin);
            p.Enregistrer();
            Assert.That(p.FichierLu, Is.False, "enregistrer n'est pas lire");
            Assert.That(PreferencesDuTemps.Lire(temps, Chemin).FichierLu, Is.True, "le fichier enregistré n'est pas dit lu");
        }

        [Test]
        public void LaFenetreResteDansSesBornesEtSurSesCrans()
        {
            var p = new PreferencesDuTemps(temps, null);
            p.ReglerLaFenetre(temps.demiFenetreMax * 10);
            Assert.That(p.DemiFenetreMs, Is.EqualTo(temps.demiFenetreMax));
            p.ReglerLaFenetre(-temps.demiFenetreMax);
            Assert.That(p.DemiFenetreMs, Is.EqualTo(temps.demiFenetreMin));
            p.ReglerLaFenetre(temps.demiFenetreMin + temps.pasDeLaFenetre * 1.4f);
            Assert.That(p.DemiFenetreMs, Is.EqualTo(temps.demiFenetreMin + temps.pasDeLaFenetre).Within(1e-4), "ramenée au cran le plus proche");

            p.ReglerLaFenetre(temps.demiFenetreDeDepart);
            p.ElargirLaFenetre(1);
            Assert.That(p.DemiFenetreMs, Is.EqualTo(temps.demiFenetreDeDepart + temps.pasDeLaFenetre).Within(1e-4));
            p.ElargirLaFenetre(-2);
            Assert.That(p.DemiFenetreMs, Is.EqualTo(temps.demiFenetreDeDepart - temps.pasDeLaFenetre).Within(1e-4));
            for (int i = 0; i < 1000; i++) p.ElargirLaFenetre(1);
            Assert.That(p.DemiFenetreMs, Is.EqualTo(temps.demiFenetreMax));
        }

        [Test]
        public void LeDecalageResteDansSesBornes()
        {
            var p = new PreferencesDuTemps(temps, null);
            p.ReglerLeDecalage(temps.decalageMax * 3);
            Assert.That(p.DecalageMs, Is.EqualTo(temps.decalageMax));
            p.ReglerLeDecalage(-temps.decalageMax * 3);
            Assert.That(p.DecalageMs, Is.EqualTo(-temps.decalageMax));
            p.ReglerLeDecalage(float.NaN);
            Assert.That(p.DecalageMs, Is.EqualTo(-temps.decalageMax), "un nombre illisible ne change rien");
        }

        [Test]
        public void LesPreferencesSEnregistrentEtSeRelisent()
        {
            var p = new PreferencesDuTemps(temps, Chemin);
            p.ElargirLaFenetre(2);
            p.ReglerLeDecalage(temps.decalageMax / 5);
            p.Enregistrer();

            var relues = PreferencesDuTemps.Lire(temps, Chemin);
            Assert.That(relues.DemiFenetreMs, Is.EqualTo(p.DemiFenetreMs));
            Assert.That(relues.DecalageMs, Is.EqualTo(p.DecalageMs));
        }

        // Le battement au sol est caché au départ ; affiché, il s'enregistre et se relit, et caché de nouveau aussi.
        [Test]
        public void LeBattementAuSolEstCacheAuDepartEtSEnregistre()
        {
            var p = new PreferencesDuTemps(temps, Chemin);
            Assert.That(p.BattementAuSol, Is.False, "le battement au sol est affiché au départ");

            p.BattementAuSol = true;
            p.Enregistrer();
            var relues = PreferencesDuTemps.Lire(temps, Chemin);
            Assert.That(relues.FichierLu, Is.True);
            Assert.That(relues.BattementAuSol, Is.True, "le battement affiché ne se relit pas");

            relues.BattementAuSol = false;
            relues.Enregistrer();
            Assert.That(PreferencesDuTemps.Lire(temps, Chemin).BattementAuSol, Is.False, "le battement caché de nouveau ne se relit pas");
        }

        // Un fichier écrit avant que le battement s'enregistre n'a que la fenêtre et le décalage : il se lit, ses valeurs
        // restent, et le battement y vaut « caché ».
        [Test]
        public void UnFichierSansLeBattementSeLitEtLeCache()
        {
            Directory.CreateDirectory(dossier);
            float fenetre = temps.demiFenetreDeDepart + temps.pasDeLaFenetre;
            float decalage = temps.decalageMax / 5;
            File.WriteAllText(Chemin, "{\"demiFenetre\":" + fenetre.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + ",\"decalage\":" + decalage.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}");

            var p = PreferencesDuTemps.Lire(temps, Chemin);
            Assert.That(p.FichierLu, Is.True, "un fichier d'avant le battement n'est pas lu : le premier lancement reviendrait");
            Assert.That(p.DemiFenetreMs, Is.EqualTo(fenetre).Within(1e-4));
            Assert.That(p.DecalageMs, Is.EqualTo(decalage).Within(1e-4));
            Assert.That(p.BattementAuSol, Is.False, "un fichier sans la clé affiche le battement");
        }

        // Les chiffres des dégâts sont affichés au départ ; cachés, ils s'enregistrent et se relisent, et affichés de
        // nouveau aussi. Le battement ne bouge pas avec eux.
        [Test]
        public void LesChiffresSontAffichesAuDepartEtSEnregistrent()
        {
            var p = new PreferencesDuTemps(temps, Chemin);
            Assert.That(p.ChiffresAffiches, Is.True, "les chiffres des dégâts sont cachés au départ");

            p.ChiffresAffiches = false;
            p.Enregistrer();
            var relues = PreferencesDuTemps.Lire(temps, Chemin);
            Assert.That(relues.FichierLu, Is.True);
            Assert.That(relues.ChiffresAffiches, Is.False, "les chiffres cachés ne se relisent pas");
            Assert.That(relues.BattementAuSol, Is.False, "cacher les chiffres affiche le battement");

            relues.ChiffresAffiches = true;
            relues.Enregistrer();
            Assert.That(PreferencesDuTemps.Lire(temps, Chemin).ChiffresAffiches, Is.True, "les chiffres affichés de nouveau ne se relisent pas");
        }

        // Un fichier écrit avant que les chiffres s'enregistrent n'a pas leur clé : il se lit, le battement qu'il garde reste,
        // et les chiffres y sont affichés. Le même fichier qui porte la clé les cache : la lecture sait échouer.
        [Test]
        public void UnFichierSansLaCleDesChiffresLesAffiche()
        {
            Directory.CreateDirectory(dossier);
            string avant = "{\"demiFenetre\":" + temps.demiFenetreDeDepart.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + ",\"decalage\":0,\"battementAuSol\":true";
            File.WriteAllText(Chemin, avant + "}");

            var p = PreferencesDuTemps.Lire(temps, Chemin);
            Assert.That(p.FichierLu, Is.True, "un fichier d'avant les chiffres n'est pas lu : le premier lancement reviendrait");
            Assert.That(p.BattementAuSol, Is.True);
            Assert.That(p.ChiffresAffiches, Is.True, "un fichier sans la clé cache les chiffres");

            File.WriteAllText(Chemin, avant + ",\"chiffresCaches\":true}");
            Assert.That(PreferencesDuTemps.Lire(temps, Chemin).ChiffresAffiches, Is.False, "la clé qui cache les chiffres n'est pas lue");
        }

        // Un fichier abîmé rend les réglages de départ : les chiffres y sont affichés.
        [Test]
        public void UnFichierAbimeAfficheLesChiffres()
        {
            Directory.CreateDirectory(dossier);
            File.WriteAllText(Chemin, "{ ceci n'est pas du json");
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("PRÉFÉRENCES"));
            Assert.That(PreferencesDuTemps.Lire(temps, Chemin).ChiffresAffiches, Is.True);
        }

        [Test]
        public void UnFichierAbimeRendLesReglagesDeDepart()
        {
            Directory.CreateDirectory(dossier);
            File.WriteAllText(Chemin, "{ ceci n'est pas du json");
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("PRÉFÉRENCES"));

            var p = PreferencesDuTemps.Lire(temps, Chemin);
            Assert.That(p.DemiFenetreMs, Is.EqualTo(temps.demiFenetreDeDepart));
            Assert.That(p.DecalageMs, Is.EqualTo(temps.decalageDeDepart));
            Assert.That(p.FichierLu, Is.False, "un fichier abîmé est dit lu");
        }

        [Test]
        public void UnFichierHorsDesBornesEstRameneDedans()
        {
            Directory.CreateDirectory(dossier);
            File.WriteAllText(Chemin, "{\"demiFenetre\": 100000, \"decalage\": -100000}");

            var p = PreferencesDuTemps.Lire(temps, Chemin);
            Assert.That(p.DemiFenetreMs, Is.EqualTo(temps.demiFenetreMax));
            Assert.That(p.DecalageMs, Is.EqualTo(-temps.decalageMax));
        }
    }
}
