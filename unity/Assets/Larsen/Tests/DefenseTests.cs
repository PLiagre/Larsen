using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // La défense du héros contre le coup de l'ennemi, en scène. Un joueur scripté pare ou dashe à un écart connu du temps
    // de la frappe, posé à l'échantillon près sur une horloge audio que le test déplace image par image. Le héros et
    // l'ennemi sont posés loin de l'arène, l'ennemi à portée : sa zone couvre le héros. Le héros passe avant l'ennemi à
    // chaque image, comme dans le jeu. Tous les chiffres viennent des réglages livrés ; seul un dash court, dans une
    // copie du réglage, laisse le corps dans la zone.
    public class DefenseTests
    {
        static readonly Vector3 AILLEURS = new Vector3(300, 0, 300);
        const int FREQUENCE = 48000;
        // Le temps du morceau où l'ennemi décide son attaque, à mi-chemin du temps d'avant : l'annonce commence ici.
        const int TEMPS_DU_DEBUT = 8;
        // L'écart, en échantillons, entre deux images du joueur scripté : 4 ms.
        const int PAS_DE_L_IMAGE = 192;

        // Une horloge audio arrêtée, que le test pose où il veut.
        sealed class SourceAudioPosee : ISourceAudio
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
        SourceAudioPosee source;
        PreferencesDuTemps preferences;
        readonly List<GameObject> poses = new List<GameObject>();
        readonly List<IssueDuCoup> issues = new List<IssueDuCoup>();
        readonly List<GesteDuHeros> gestes = new List<GesteDuHeros>();

        long EchantillonsParTemps => (long)Math.Round(60.0 / temps.tempo * FREQUENCE);
        long Frappe => (TEMPS_DU_DEBUT + reglagesDeLEnnemi.tempsDAnnonce) * EchantillonsParTemps;
        long DemiFenetre => (long)Math.Round(preferences.DemiFenetreMs / 1000 * FREQUENCE);
        long DemiTemps => EchantillonsParTemps / 2;
        static long Ms(double ms) => (long)Math.Round(ms / 1000 * FREQUENCE);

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
            source = new SourceAudioPosee { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True);

            var objet = Poser(new GameObject("Héros d'essai"));
            controle = objet.AddComponent<ControleDuHeros>();
            controle.reglages = reglages;
            controle.horloge = horloge;
            controle.Placer(AILLEURS + Vector3.up);
            controle.UnGesteEstJuge += gestes.Add;

            var corps = Poser(new GameObject("Ennemi d'essai"));
            corps.AddComponent<MeshFilter>();
            corps.AddComponent<MeshRenderer>();
            ennemi = corps.AddComponent<ControleDeLEnnemi>();
            ennemi.reglages = reglagesDeLEnnemi;
            ennemi.heros = controle;
            ennemi.horloge = horloge;
            // À mi-portée de déclenchement : l'ennemi frappe sans approcher, et sa zone couvre le héros.
            PoserLEnnemi(controle.transform.position + Vector3.right * (reglagesDeLEnnemi.porteeDeDeclenchement * 0.8f));
            ennemi.UnCoupEstResolu += issues.Add;
            ennemi.UnCoupEstResolu += issue =>
            {
                herosEclaire = controle.Eclaire;
                ennemiEclaire = ennemi.Eclaire;
            };
            Physics.SyncTransforms();
        }

        // Les éclairs, lus à l'instant où le coup se résout : ils s'éteignent avant la fin de la partie jouée.
        bool herosEclaire, ennemiEclaire;

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in poses)
                if (objet != null) Object.DestroyImmediate(objet);
            poses.Clear();
            issues.Clear();
            gestes.Clear();
            herosEclaire = ennemiEclaire = false;
            Object.DestroyImmediate(reglages);
            Object.DestroyImmediate(temps);
            Object.DestroyImmediate(reglagesDeLEnnemi);
        }

        GameObject Poser(GameObject objet)
        {
            poses.Add(objet);
            return objet;
        }

        void PoserLEnnemi(Vector3 position)
        {
            ennemi.CorpsDeLEnnemi.enabled = false;
            ennemi.transform.position = position;
            ennemi.CorpsDeLEnnemi.enabled = true;
            Physics.SyncTransforms();
        }

        void PoserLHorloge(long echantillons) => source.TempsDsp = horloge.Depart + (double)echantillons / FREQUENCE;

        // Le dash court : il laisse le corps du héros dans la zone.
        void RaccourcirLeDash() => reglages.distanceDuDash = reglagesDeLEnnemi.rayonDeLaZone / 4;

        // Joue une attaque de l'ennemi, du milieu du temps qui précède son début jusqu'après sa résolution, image par
        // image. Le joueur presse `action` à `ecart` échantillons du temps de la frappe (aucune si nulle), le dash vers
        // l'arrière. Rend l'issue du coup, qui doit être la seule.
        IssueDuCoup Jouer(ActionDuHeros? action, long ecart)
        {
            long debut = TEMPS_DU_DEBUT * EchantillonsParTemps - DemiTemps;
            long fin = Frappe + Ms(300) + Math.Max(0, ecart);
            long presse = Frappe + ecart;
            var images = new SortedSet<long>();
            for (long e = debut; e <= fin; e += PAS_DE_L_IMAGE) images.Add(e);
            images.Add(presse);

            long precedente = debut;
            foreach (long image in images)
            {
                PoserLHorloge(image);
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
                if (image == debut)
                {
                    Assert.That(ennemi.Automate.Etat, Is.EqualTo(EtatDeLEnnemi.Annonce), "l'ennemi n'annonce pas son coup");
                    Assert.That(ennemi.Automate.Attaque.Frappe * EchantillonsParTemps, Is.EqualTo(Frappe), "l'attaque ne frappe pas sur le temps attendu");
                    Assert.That(Dedans(), Is.True, "la zone ne couvre pas le héros : le test ne prouve rien");
                }
            }
            Assert.That(issues, Has.Count.EqualTo(1), "le coup ne s'est pas résolu une fois");
            return issues[0];
        }

        bool Dedans()
        {
            var ou = controle.transform.position;
            return ennemi.Automate.Attaque.Touche(new Vector2(ou.x, ou.z), controle.Corps.radius);
        }

        void PersonneNePerdRien()
        {
            Assert.That(controle.PointsDeVie, Is.EqualTo(reglages.pointsDeVie), "le héros a perdu des points");
            Assert.That(ennemi.Automate.PointsDeVie, Is.EqualTo(reglagesDeLEnnemi.pointsDeVie), "l'ennemi a perdu des points");
        }

        long[] SurLeTemps => new[] { 0, -DemiFenetre, DemiFenetre };

        [Test]
        public void SurLeTempsEtAuxBornesLaParadeRenvoie()
        {
            foreach (long ecart in SurLeTemps)
            {
                Ranger();
                Preparer();
                Assert.That(Jouer(ActionDuHeros.Parade, ecart), Is.EqualTo(IssueDuCoup.Renvoye), "parade à " + ecart + " échantillons");
                Assert.That(gestes[0].SurLeTemps, Is.True);
                Assert.That(controle.PointsDeVie, Is.EqualTo(reglages.pointsDeVie), "le héros perd des points sur un renvoi");
                Assert.That(ennemi.Automate.PointsDeVie, Is.EqualTo(reglagesDeLEnnemi.pointsDeVie - reglagesDeLEnnemi.degatsDuRenvoi).Within(1e-4),
                    "l'ennemi ne perd pas les dégâts du renvoi");
                Assert.That(ennemi.Automate.Etat, Is.EqualTo(EtatDeLEnnemi.Etourdi), "le renvoi n'étourdit pas l'ennemi");
                Assert.That(ennemiEclaire, Is.True, "l'ennemi renvoyé ne s'éclaire pas");
            }
        }

        [Test]
        public void SurLeTempsEtAuxBornesLeDashTraverseSansDegatMemeDansLaZone()
        {
            foreach (long ecart in SurLeTemps)
            {
                Ranger();
                Preparer();
                RaccourcirLeDash();
                Assert.That(Jouer(ActionDuHeros.Dash, ecart), Is.EqualTo(IssueDuCoup.Traverse), "dash à " + ecart + " échantillons");
                Assert.That(Dedans(), Is.True, "le dash court a fait sortir le héros : c'est la zone, pas le temps, qui l'a protégé");
                PersonneNePerdRien();
            }
        }

        // Hors du temps, la parade en cours bloque : en avance d'un échantillon au-delà de la borne, et au demi-temps.
        [Test]
        public void HorsDuTempsLaParadeBloqueSansRenvoyer()
        {
            foreach (long ecart in new[] { -DemiFenetre - 1, -DemiTemps })
            {
                Ranger();
                Preparer();
                Assert.That(Jouer(ActionDuHeros.Parade, ecart), Is.EqualTo(IssueDuCoup.Bloque), "parade à " + ecart + " échantillons");
                Assert.That(gestes[0].SurLeTemps, Is.False);
                PersonneNePerdRien();
                Assert.That(ennemi.Automate.Etat, Is.EqualTo(EtatDeLEnnemi.Recuperation), "une parade hors du temps étourdit l'ennemi");
            }
        }

        // Hors du temps, le dash emporte le corps sur toute sa distance : sorti de la zone, il évite le coup.
        [Test]
        public void HorsDuTempsLeDashEviteLeCoupSIlSortDeLaZone()
        {
            foreach (long ecart in new[] { -DemiFenetre - 1, -DemiTemps })
            {
                Ranger();
                Preparer();
                var depart = controle.transform.position;
                Assert.That(Jouer(ActionDuHeros.Dash, ecart), Is.EqualTo(IssueDuCoup.Evite), "dash à " + ecart + " échantillons");
                Assert.That(gestes[0].SurLeTemps, Is.False);
                Assert.That(Vector3.Distance(depart, controle.transform.position), Is.EqualTo(reglages.distanceDuDash).Within(controle.Corps.skinWidth),
                    "le dash hors du temps est raccourci");
                PersonneNePerdRien();
            }
        }

        [Test]
        public void HorsDuTempsUnDashQuiResteDansLaZoneEstTouche()
        {
            RaccourcirLeDash();
            Assert.That(Jouer(ActionDuHeros.Dash, -DemiTemps), Is.EqualTo(IssueDuCoup.Touche));
            Assert.That(Dedans(), Is.True);
            Assert.That(controle.PointsDeVie, Is.EqualTo(reglages.pointsDeVie - reglagesDeLEnnemi.degatsDuCoup));
        }

        // Pressés après la fin de la fenêtre, la parade et le dash arrivent trop tard : le coup est déjà parti.
        [TestCase(ActionDuHeros.Parade)]
        [TestCase(ActionDuHeros.Dash)]
        public void UnGestePresseApresLaFenetreArriveTropTard(ActionDuHeros action)
        {
            Assert.That(Jouer(action, DemiFenetre + Ms(60)), Is.EqualTo(IssueDuCoup.Touche));
            Assert.That(controle.PointsDeVie, Is.EqualTo(reglages.pointsDeVie - reglagesDeLEnnemi.degatsDuCoup));
        }

        [Test]
        public void SansDefenseLeHerosDansLaZoneEstTouche()
        {
            Assert.That(Jouer(null, 0), Is.EqualTo(IssueDuCoup.Touche));
            Assert.That(controle.PointsDeVie, Is.EqualTo(reglages.pointsDeVie - reglagesDeLEnnemi.degatsDuCoup));
            Assert.That(herosEclaire, Is.True, "le héros touché ne s'éclaire pas");
            Assert.That(ennemi.Automate.PointsDeVie, Is.EqualTo(reglagesDeLEnnemi.pointsDeVie));
        }

        // Un décalage calibré de +30 ms : la fenêtre de la défense va de -60 à +120 ms autour de la frappe, et le coup se
        // résout à +120 ms.
        [Test]
        public void UnDecalageCalibreDeplaceLaFenetreDeLaDefense()
        {
            const double DECALAGE_MS = 30;
            long tard = DemiFenetre + Ms(DECALAGE_MS / 2);
            Assert.That(Jouer(ActionDuHeros.Parade, tard), Is.EqualTo(IssueDuCoup.Touche), "sans décalage, la parade en retard arrive après le coup");

            Ranger();
            Preparer();
            preferences.ReglerLeDecalage((float)DECALAGE_MS);
            Assert.That(Jouer(ActionDuHeros.Parade, tard), Is.EqualTo(IssueDuCoup.Renvoye), "le décalage ne fait pas passer sur le temps la parade en retard");

            Ranger();
            Preparer();
            preferences.ReglerLeDecalage((float)DECALAGE_MS);
            Assert.That(Jouer(ActionDuHeros.Parade, -DemiFenetre + Ms(DECALAGE_MS / 2)), Is.EqualTo(IssueDuCoup.Bloque),
                "le décalage ne retire pas de la fenêtre la parade en avance");
        }

        [Test]
        public void AZeroPointDeVieLeHerosTombeUneFoisEtLaSceneRecommence()
        {
            var objet = Poser(new GameObject("Recommencement d'essai"));
            var recommencement = objet.AddComponent<Recommencement>();
            Assert.That(recommencement.Recommencer, Is.Not.Null, "le recommencement ne fait rien par défaut");
            int recommence = 0;
            recommencement.Recommencer = () => recommence++;
            recommencement.heros = controle;
            recommencement.Brancher();
            recommencement.Brancher();
            int chutes = 0;
            controle.EstTombe += () => chutes++;

            controle.Recevoir(reglages.pointsDeVie - reglagesDeLEnnemi.degatsDuCoup);
            Assert.That(recommence, Is.EqualTo(0));
            Assert.That(Jouer(null, 0), Is.EqualTo(IssueDuCoup.Touche));
            Assert.That(controle.Tombe, Is.True);
            Assert.That(chutes, Is.EqualTo(1));

            // La chute reste à l'écran `dureeDeLaChute` : la scène ne recommence ni à l'image de la chute, ni avant la fin.
            Assert.That(recommencement.ChuteEnCours, Is.True, "la chute du héros n'est pas en cours");
            Assert.That(recommence, Is.EqualTo(0), "la scène recommence à l'image même de la chute : elle ne se voit pas");
            const int PAS = 10;
            for (int i = 0; i < PAS - 1; i++) recommencement.Avancer(reglages.dureeDeLaChute / PAS);
            Assert.That(recommence, Is.EqualTo(0), "la scène recommence avant la fin de la chute");
            recommencement.Avancer(reglages.dureeDeLaChute / PAS * 2);
            Assert.That(recommence, Is.EqualTo(1), "la chute du héros ne recommence pas la scène, ou la recommence deux fois");
            Assert.That(recommencement.Recommencements, Is.EqualTo(1));
            Assert.That(recommencement.ChuteEnCours, Is.False);
            controle.Recevoir(1);
            recommencement.Avancer(reglages.dureeDeLaChute * 2);
            Assert.That(recommence, Is.EqualTo(1), "la scène recommence une seconde fois");
        }

        // Tombé, le héros suspend le combat par lui-même : l'ennemi ne résout plus rien, sa zone est abandonnée, et les
        // pressions du héros ne font rien.
        [Test]
        public void TombeLeHerosSuspendLeCombatEtSesPressionsNeFontRien()
        {
            controle.Recevoir(reglages.pointsDeVie - reglagesDeLEnnemi.degatsDuCoup);
            Assert.That(controle.CombatSuspendu, Is.False, "le combat est suspendu avant la chute");
            Assert.That(Jouer(null, 0), Is.EqualTo(IssueDuCoup.Touche));
            Assert.That(controle.Tombe, Is.True);
            Assert.That(controle.CombatSuspendu, Is.True, "le héros tombé ne suspend pas le combat");
            controle.SuspendreLeCombat(false);
            Assert.That(controle.CombatSuspendu, Is.True, "une pause refermée pendant la chute relance le combat");

            int coups = ennemi.CoupsResolus;
            int lancees = ennemi.Automate.AttaquesLancees;
            for (int t = 1; t <= 16; t++)
            {
                PoserLHorloge((TEMPS_DU_DEBUT + reglagesDeLEnnemi.tempsDAnnonce + t) * EchantillonsParTemps);
                controle.Avancer(0.016f);
                ennemi.Avancer(0.016f);
            }
            Assert.That(ennemi.CoupsResolus, Is.EqualTo(coups), "l'ennemi frappe encore le héros tombé");
            Assert.That(ennemi.Automate.AttaquesLancees, Is.EqualTo(lancees), "l'ennemi annonce encore un coup sur le héros tombé");

            int avant = gestes.Count;
            foreach (ActionDuHeros action in System.Enum.GetValues(typeof(ActionDuHeros)))
                Assert.That(controle.Commander(action), Is.False, "le héros tombé lance encore : " + action);
            Assert.That(gestes.Count, Is.EqualTo(avant), "un geste du héros tombé a été jugé");
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre).Or.EqualTo(EtatDuHeros.Recuperation).Or.EqualTo(EtatDuHeros.RecuperationDeLaParade));
        }

        [Test]
        public void LeCoupDuHerosBlesseLEnnemiBonusDuTempsCompris()
        {
            PoserLHorloge(TEMPS_DU_DEBUT * EchantillonsParTemps);
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.right), Is.True);
            Assert.That(gestes[0].SurLeTemps, Is.True);
            float degats = controle.DegatsDuCoup;
            Assert.That(degats, Is.GreaterThan(reglages.degatsDuCoup), "le coup sur le temps n'a pas son bonus : le test ne prouve rien");
            for (int i = 0; i < 100 && controle.CoupsPortes == 0; i++) controle.Avancer(reglages.dureeDuCoup / 4);
            Assert.That(controle.CoupsPortes, Is.EqualTo(1), "le coup du héros ne touche pas l'ennemi");
            Assert.That(ennemi.Automate.PointsDeVie, Is.EqualTo(reglagesDeLEnnemi.pointsDeVie - degats).Within(1e-4));
            Assert.That(ennemi.Eclaire, Is.True, "l'ennemi touché ne s'éclaire pas");
            var bloc = new MaterialPropertyBlock();
            ennemi.GetComponent<Renderer>().GetPropertyBlock(bloc);
            Assert.That(bloc.GetColor(Shader.PropertyToID("_BaseColor")), Is.EqualTo(Color.white));
        }

        [Test]
        public void TombeLEnnemiDisparaitNeSeTouchePlusPuisRevientASaPlace()
        {
            PoserLHorloge(TEMPS_DU_DEBUT * EchantillonsParTemps);
            ennemi.Avancer(0);
            var place = ennemi.transform.position;
            PoserLEnnemi(place + Vector3.forward * 3);

            ennemi.Encaisser(reglages, reglagesDeLEnnemi.pointsDeVie);
            Assert.That(ennemi.Automate.Etat, Is.EqualTo(EtatDeLEnnemi.Tombe));
            Assert.That(ennemi.Touchable, Is.False, "l'ennemi tombé se touche encore");
            Assert.That(ennemi.CorpsDeLEnnemi.enabled, Is.False, "le corps de l'ennemi tombé arrête encore le héros");
            Assert.That(ennemi.GetComponent<Renderer>().enabled, Is.False, "l'ennemi tombé se voit encore");

            PoserLHorloge((TEMPS_DU_DEBUT + reglagesDeLEnnemi.tempsAvantLeRetour) * EchantillonsParTemps);
            ennemi.Avancer(0);
            Assert.That(ennemi.Automate.Etat, Is.EqualTo(EtatDeLEnnemi.Approche));
            Assert.That(ennemi.Automate.PointsDeVie, Is.EqualTo(reglagesDeLEnnemi.pointsDeVie));
            Assert.That(ennemi.Touchable, Is.True);
            Assert.That(ennemi.CorpsDeLEnnemi.enabled, Is.True);
            Assert.That(ennemi.GetComponent<Renderer>().enabled, Is.True);
            Assert.That(Vector3.Distance(ennemi.transform.position, place), Is.LessThan(1e-4), "l'ennemi ne revient pas à sa place");
        }

        // Posé de dos, l'ennemi qui décide son attaque dès son premier pas se tourne quand même vers le héros.
        [Test]
        public void LEnnemiQuiDecideSonAttaqueRegardeLeHeros()
        {
            ennemi.transform.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            PoserLHorloge(TEMPS_DU_DEBUT * EchantillonsParTemps - DemiTemps);
            ennemi.Avancer(0);
            Assert.That(ennemi.Automate.Etat, Is.EqualTo(EtatDeLEnnemi.Annonce), "l'ennemi n'a pas décidé son attaque : le test ne prouve rien");
            var versLeHeros = Vector3.ProjectOnPlane(controle.transform.position - ennemi.transform.position, Vector3.up).normalized;
            Assert.That(Vector3.Angle(ennemi.transform.forward, versLeHeros), Is.LessThan(1), "l'ennemi annonce son coup sans regarder le héros");
        }

        [Test]
        public void PoseLEnnemiRepartFraisEtRevientDesormaisLa()
        {
            PoserLHorloge(TEMPS_DU_DEBUT * EchantillonsParTemps);
            ennemi.Avancer(0);
            Assert.That(ennemi.Automate.Etat, Is.EqualTo(EtatDeLEnnemi.Annonce), "l'ennemi n'a pas décidé son attaque : le test ne prouve rien");
            ennemi.Encaisser(reglages, reglagesDeLEnnemi.pointsDeVie);
            Assert.That(ennemi.Automate.Etat, Is.EqualTo(EtatDeLEnnemi.Tombe));

            var ailleurs = ennemi.transform.position + Vector3.back * 3;
            ennemi.Poser(ailleurs);
            Assert.That(ennemi.Automate.Etat, Is.EqualTo(EtatDeLEnnemi.Attente), "posé, l'ennemi garde son état d'avant : il devait repartir en attente");
            Assert.That(ennemi.Eveille, Is.False);
            Assert.That(ennemi.Automate.PointsDeVie, Is.EqualTo(reglagesDeLEnnemi.pointsDeVie), "posé, l'ennemi n'a pas sa vie pleine");
            Assert.That(ennemi.Touchable, Is.True);
            Assert.That(ennemi.CorpsDeLEnnemi.enabled, Is.True, "posé, l'ennemi n'a pas de corps");
            Assert.That(ennemi.GetComponent<Renderer>().enabled, Is.True, "posé, l'ennemi ne se voit pas");
            Assert.That(Vector3.Distance(ennemi.transform.position, ailleurs), Is.LessThan(1e-4));

            ennemi.Encaisser(reglages, reglagesDeLEnnemi.pointsDeVie);
            PoserLHorloge((TEMPS_DU_DEBUT + reglagesDeLEnnemi.tempsAvantLeRetour + 1) * EchantillonsParTemps);
            PoserLEnnemi(ailleurs + Vector3.left * 2);
            ennemi.Avancer(0);
            Assert.That(Vector3.Distance(ennemi.transform.position, ailleurs), Is.LessThan(1e-4), "après sa chute, l'ennemi ne revient pas là où il a été posé");
        }

        [Test]
        public void LEnnemiMarcheSurLeHerosSansTraverserLesBords()
        {
            controle.horloge = null;
            ennemi.horloge = null;
            PoserLEnnemi(controle.transform.position + Vector3.right * 10);
            // Posé plus loin que sa portée d'éveil, il attendrait : le test l'éveille pour le voir marcher.
            ennemi.Automate.Eveiller();
            var mur = Poser(GameObject.CreatePrimitive(PrimitiveType.Cube));
            mur.name = "Bord d'essai";
            mur.transform.position = controle.transform.position + Vector3.right * 5;
            mur.transform.localScale = new Vector3(0.5f, 4, 10);
            Physics.SyncTransforms();

            for (int i = 0; i < 600; i++) ennemi.Avancer(1f / 60);
            Assert.That(ennemi.transform.position.x, Is.GreaterThan(mur.transform.position.x), "l'ennemi a traversé le bord");
            Assert.That(ennemi.transform.position.x, Is.LessThan(controle.transform.position.x + 10 - 1), "l'ennemi n'a pas marché vers le héros");

            Object.DestroyImmediate(mur);
            Physics.SyncTransforms();
            for (int i = 0; i < 600; i++) ennemi.Avancer(1f / 60);
            float distance = Vector3.Distance(Vector3.ProjectOnPlane(ennemi.transform.position - controle.transform.position, Vector3.up), Vector3.zero);
            Assert.That(distance, Is.EqualTo(reglagesDeLEnnemi.porteeDeDeclenchement).Within(ennemi.CorpsDeLEnnemi.skinWidth + 1e-3),
                "l'ennemi ne s'arrête pas à sa portée");
        }

        [Test]
        public void LEnnemiPasseApresLeHerosAChaqueImage()
        {
            int Ordre(Type type) => type.GetCustomAttribute<DefaultExecutionOrder>()?.order ?? 0;
            Assert.That(Ordre(typeof(ControleDeLEnnemi)), Is.GreaterThan(Ordre(typeof(ControleDuHeros))),
                "l'ennemi résoudrait son coup avant que la pression de l'image soit jugée");
        }

        [TestCase(-1, -1, false, true, IssueDuCoup.Touche)]
        [TestCase(-1, -1, false, false, IssueDuCoup.Evite)]
        [TestCase(-1, -1, true, true, IssueDuCoup.Bloque)]
        [TestCase(-1, 10, false, true, IssueDuCoup.Traverse)]
        [TestCase(10, -1, true, true, IssueDuCoup.Renvoye)]
        [TestCase(10, 10, false, true, IssueDuCoup.Renvoye)]
        [TestCase(9, 9, false, true, IssueDuCoup.Touche)]
        [TestCase(9, 11, true, false, IssueDuCoup.Bloque)]
        public void LIssueSuitLOrdreDeLaDefense(long parade, long dash, bool bloque, bool dedans, IssueDuCoup attendue)
        {
            Assert.That(Defense.Juger(10, parade, dash, bloque, dedans), Is.EqualTo(attendue));
        }
    }
}
