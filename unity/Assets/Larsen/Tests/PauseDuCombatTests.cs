using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le combat suspendu par la pause, en scène. Le héros et l'ennemi sont posés loin de l'arène, l'ennemi à portée : sa
    // zone couvre le héros. La pause est la vraie, reliée au héros, et l'horloge audio est posée par le test, image par
    // image. À chaque image, la pause passe avant le héros, et le héros avant l'ennemi, comme dans le jeu.
    //   - Pause ouverte pendant 30 s d'horloge audio : aucun coup ne se résout, le héros garde sa vie, la scène ne
    //     recommence pas, la zone est cachée. Le même montage pause fermée touche le héros.
    //   - Après une reprise, à 50 instants différents de l'annonce : le coup suivant ne frappe pas avant `tempsDAnnonce`
    //     temps comptés depuis la reprise, ni plus d'un temps après cette borne.
    //   - La pression qui ferme la pause (Espace, le bouton sud, un clic) ne fait ni dasher ni frapper le héros, à son
    //     image comme aux suivantes tant que le bouton reste tenu ; le clavier, la souris et la manette sont simulés par
    //     le paquet Input System.
    // Tous les chiffres viennent des réglages livrés, copiés pour qu'un test puisse en changer un.
    public class PauseDuCombatTests : InputTestFixture
    {
        static readonly Vector3 AILLEURS = new Vector3(-300, 0, 300);
        const int FREQUENCE = 48000;
        const string CHEMIN_DU_DANGER = "Assets/Larsen/Rendu/Danger.mat";
        // Le temps du morceau d'où le montage part, à mi-chemin du temps d'avant.
        const int PREMIER_TEMPS = 8;
        // L'écart entre deux images, en échantillons : 4 ms pour les reprises, environ 16,7 ms pour la longue pause.
        const int PAS_FIN = 192;
        const int PAS_LONG = 800;
        const double TRENTE_SECONDES = 30;
        const int REPRISES = 50;
        // Le plus d'images qu'une attente peut durer avant que le test ne la dise bloquée.
        const int IMAGES_MAX = 20000;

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
        ZoneDuDanger zone;
        HorlogeDuMorceau horloge;
        EcranDuTemps pause;
        SourceAudioPosee source;
        Keyboard clavier;
        Mouse souris;
        Gamepad manette;
        int recommencements;
        long echantillons;
        readonly List<GameObject> poses = new List<GameObject>();
        readonly List<GesteDuHeros> gestes = new List<GesteDuHeros>();

        long EchantillonsParTemps => (long)Math.Round(60.0 / temps.tempo * FREQUENCE);

        public override void Setup()
        {
            base.Setup();
            clavier = InputSystem.AddDevice<Keyboard>();
            souris = InputSystem.AddDevice<Mouse>();
            manette = InputSystem.AddDevice<Gamepad>();

            reglages = HerosTests.ReglageLivre();
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            reglagesDeLEnnemi = EnnemiTests.ReglageLivre();

            var morceau = Poser(new GameObject("Morceau d'essai", typeof(AudioSource)));
            horloge = morceau.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            source = new SourceAudioPosee { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True);

            controle = Poser(new GameObject("Héros d'essai")).AddComponent<ControleDuHeros>();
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
            ennemi.CorpsDeLEnnemi.enabled = false;
            ennemi.transform.position = controle.transform.position + Vector3.right * (reglagesDeLEnnemi.porteeDeDeclenchement * 0.8f);
            ennemi.CorpsDeLEnnemi.enabled = true;

            var danger = AssetDatabase.LoadAssetAtPath<Material>(CHEMIN_DU_DANGER);
            Assert.That(danger, Is.Not.Null, "la matière du danger n'est pas à " + CHEMIN_DU_DANGER);
            zone = Poser(new GameObject("Zone d'essai")).AddComponent<ZoneDuDanger>();
            zone.ennemi = ennemi;
            zone.matiere = danger;

            var recommencement = Poser(new GameObject("Recommencement d'essai")).AddComponent<Recommencement>();
            recommencements = 0;
            recommencement.Recommencer = () => recommencements++;
            recommencement.heros = controle;
            recommencement.Brancher();

            pause = Poser(new GameObject("Pause d'essai")).AddComponent<EcranDuTemps>();
            pause.horloge = horloge;
            pause.heros = controle;
            pause.Quitter = () => { };

            echantillons = PREMIER_TEMPS * EchantillonsParTemps - EchantillonsParTemps / 2;
            PoserLHorloge(echantillons);
            Physics.SyncTransforms();
        }

        public override void TearDown()
        {
            foreach (var objet in poses)
                if (objet != null) Object.DestroyImmediate(objet);
            poses.Clear();
            gestes.Clear();
            Object.DestroyImmediate(reglages);
            Object.DestroyImmediate(temps);
            Object.DestroyImmediate(reglagesDeLEnnemi);
            base.TearDown();
        }

        GameObject Poser(GameObject objet)
        {
            poses.Add(objet);
            return objet;
        }

        void PoserLHorloge(long e) => source.TempsDsp = horloge.Depart + (double)e / FREQUENCE;

        // Une image du combat, `pas` échantillons après la précédente : `avant` (la pause qui s'ouvre ou se ferme) passe
        // d'abord, puis le héros, l'ennemi et sa zone.
        void Image(long pas, Action avant = null)
        {
            echantillons += pas;
            PoserLHorloge(echantillons);
            avant?.Invoke();
            float dt = (float)pas / FREQUENCE;
            controle.Avancer(dt);
            ennemi.Avancer(dt);
            zone.Actualiser();
        }

        bool Dedans()
        {
            var ou = controle.transform.position;
            return ennemi.Automate.Attaque.Touche(new Vector2(ou.x, ou.z), controle.Corps.radius);
        }

        // Les images passent jusqu'à ce que la zone de l'ennemi se voie sur le héros.
        void AttendreLaZoneSurLeHeros()
        {
            for (int i = 0; !zone.Visible; i++)
            {
                Assert.That(i, Is.LessThan(IMAGES_MAX), "la zone de l'ennemi ne se montre jamais");
                Image(PAS_FIN);
            }
            Assert.That(ennemi.Automate.Etat, Is.EqualTo(EtatDeLEnnemi.Annonce));
            Assert.That(Dedans(), Is.True, "la zone ne couvre pas le héros : le test ne prouve rien");
            Assert.That(ennemi.CoupsResolus, Is.EqualTo(0));
        }

        void JouerTrenteSecondes(Action aChaqueImage = null)
        {
            long fin = echantillons + (long)(TRENTE_SECONDES * FREQUENCE);
            while (echantillons < fin)
            {
                Image(PAS_LONG);
                aChaqueImage?.Invoke();
            }
        }

        [Test]
        public void PauseOuverteTrenteSecondesAucunCoupNeTombe()
        {
            AttendreLaZoneSurLeHeros();
            Image(PAS_FIN, pause.Ouvrir);
            Assert.That(pause.Ouvert, Is.True);
            Assert.That(controle.CombatSuspendu, Is.True, "la pause ne suspend pas le combat");

            int imagesAvecLaZone = 0;
            JouerTrenteSecondes(() => { if (zone.Visible) imagesAvecLaZone++; });

            Assert.That(ennemi.CoupsResolus, Is.EqualTo(0), "un coup s'est résolu pendant la pause");
            Assert.That(controle.CoupsRecus, Is.EqualTo(0), "le héros a reçu un coup pendant la pause");
            Assert.That(controle.PointsDeVie, Is.EqualTo(reglages.pointsDeVie), "le héros a perdu des points pendant la pause");
            Assert.That(recommencements, Is.EqualTo(0), "la scène a recommencé pendant la pause");
            Assert.That(imagesAvecLaZone, Is.EqualTo(0), "la zone s'est montrée pendant la pause");
            Assert.That(zone.RenduDuContour.enabled || zone.RenduDuRemplissage.enabled, Is.False, "la zone est dessinée pendant la pause");
            Assert.That(ennemi.Automate.Etat, Is.Not.EqualTo(EtatDeLEnnemi.Annonce), "l'attaque annoncée n'est pas abandonnée");
            Assert.That(pause.Ouvert, Is.True, "la pause s'est refermée toute seule");
        }

        // Le même montage, pause fermée : l'ennemi touche le héros. La preuve d'au-dessus peut donc échouer.
        [Test]
        public void PauseFermeeLeMemeMontageToucheLeHeros()
        {
            AttendreLaZoneSurLeHeros();
            Image(PAS_FIN);
            JouerTrenteSecondes();
            Assert.That(ennemi.CoupsResolus, Is.GreaterThan(0));
            Assert.That(controle.CoupsRecus, Is.GreaterThan(0), "l'ennemi ne touche pas le héros pause fermée : le test ne prouve rien");
            Assert.That(controle.PointsDeVie, Is.LessThan(reglages.pointsDeVie));
        }

        [Test]
        public void PauseOuverteLEnnemiNeMarchePas()
        {
            ennemi.CorpsDeLEnnemi.enabled = false;
            ennemi.transform.position = controle.transform.position + Vector3.right * (reglagesDeLEnnemi.porteeDeDeclenchement * 4);
            ennemi.CorpsDeLEnnemi.enabled = true;
            Physics.SyncTransforms();
            // Plus loin que sa portée d'éveil, il attendrait de toute façon : éveillé, seule la pause le retient.
            ennemi.Automate.Eveiller();
            Image(PAS_LONG, pause.Ouvrir);
            var ici = ennemi.transform.position;
            JouerTrenteSecondes();
            Assert.That(Vector3.Distance(ennemi.transform.position, ici), Is.LessThan(1e-4f), "l'ennemi marche pendant la pause");
            Assert.That(ennemi.Automate.AttaquesLancees, Is.EqualTo(0), "l'ennemi décide une attaque pendant la pause");

            Image(PAS_LONG, pause.Fermer);
            for (int i = 0; i < 30; i++) Image(PAS_LONG);
            Assert.That(Vector3.Distance(ennemi.transform.position, ici), Is.GreaterThan(0.1f), "l'ennemi ne reprend pas son approche");
        }

        // Une reprise par attaque annoncée, à `REPRISES` instants répartis de la décision à la résolution : la pause
        // reste ouverte un temps variable, puis le coup suivant est relevé. Rend, pour chaque reprise, le temps qui
        // sépare la reprise de la frappe du coup suivant, en temps du morceau.
        List<double> Releve()
        {
            // Le héros encaisse un coup par reprise : avec ses points de vie livrés il tomberait, et le héros tombé suspend
            // le combat pour de bon.
            reglages.pointsDeVie = REPRISES * reglagesDeLEnnemi.degatsDuCoup * 2;
            var delais = new List<double>();
            for (int k = 0; k < REPRISES; k++)
            {
                for (int i = 0; ennemi.Automate.Etat != EtatDeLEnnemi.Annonce; i++)
                {
                    Assert.That(i, Is.LessThan(IMAGES_MAX), "l'ennemi n'annonce plus d'attaque");
                    Image(PAS_FIN);
                }
                long decision = echantillons;
                long resolution = (long)Math.Floor(ennemi.Automate.Attaque.InstantDeResolution * FREQUENCE);
                long ouverture = decision + (resolution - decision) * (2 * k + 1) / (2 * REPRISES);
                int coups = ennemi.CoupsResolus;
                while (echantillons + PAS_FIN < ouverture) Image(PAS_FIN);
                Image(Math.Max(1, ouverture - echantillons), pause.Ouvrir);
                Assert.That(ennemi.CoupsResolus, Is.EqualTo(coups), "le coup s'est résolu avant l'ouverture de la pause");

                // La pause dure d'un demi-temps à deux temps, décalée d'un nombre d'échantillons qui change à chaque fois.
                long fin = echantillons + EchantillonsParTemps * (1 + k % 4) / 2 + 37 * k;
                while (echantillons < fin) Image(PAS_FIN);
                Assert.That(ennemi.CoupsResolus, Is.EqualTo(coups), "un coup s'est résolu pendant la pause (reprise " + k + ")");

                int lancees = ennemi.Automate.AttaquesLancees;
                Image(PAS_FIN, pause.Fermer);
                long reprise = echantillons;
                for (int i = 0; ennemi.CoupsResolus == coups; i++)
                {
                    Assert.That(i, Is.LessThan(IMAGES_MAX), "aucun coup après la reprise " + k);
                    Image(PAS_FIN);
                }
                Assert.That(ennemi.Automate.AttaquesLancees, Is.GreaterThan(lancees), "le coup après la reprise n'est pas une attaque annoncée de nouveau");
                var attaque = ennemi.Automate.Attaque;
                Assert.That(attaque.InstantDeResolution * FREQUENCE, Is.LessThanOrEqualTo(echantillons), "le coup se résout avant son instant");
                delais.Add((attaque.InstantDeLaFrappe * FREQUENCE - reprise) / EchantillonsParTemps);
            }
            return delais;
        }

        // Les fautes d'un relevé de reprises : un délai sous `tempsDAnnonce` temps (le coup tombe trop tôt), ou au-delà
        // d'un temps de plus (l'annonce ne repart pas au prochain temps). Un relevé vide est une faute : il ne prouve rien.
        public static List<string> FautesDeLaReprise(IReadOnlyList<double> delais, int tempsDAnnonce)
        {
            const double JEU = 1e-6;
            if (delais.Count == 0) return new List<string> { "aucune reprise relevée : le contrôle ne prouve rien" };
            var fautes = new List<string>();
            for (int i = 0; i < delais.Count; i++)
            {
                if (delais[i] < tempsDAnnonce - JEU)
                    fautes.Add(string.Format("reprise {0} : le coup frappe {1:0.000} temps après la reprise, avant {2}", i, delais[i], tempsDAnnonce));
                else if (delais[i] > tempsDAnnonce + 1 + JEU)
                    fautes.Add(string.Format("reprise {0} : le coup frappe {1:0.000} temps après la reprise, après {2}", i, delais[i], tempsDAnnonce + 1));
            }
            return fautes;
        }

        [Test]
        public void ApresLaRepriseLAnnonceRepartEnEntier()
        {
            var delais = Releve();
            Assert.That(delais, Has.Count.EqualTo(REPRISES));
            var fautes = FautesDeLaReprise(delais, reglagesDeLEnnemi.tempsDAnnonce);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
        }

        // Un `tempsDAnnonce` changé dans la donnée déplace la borne : le relevé tient la nouvelle, et l'ancienne n'en
        // décrit plus aucun coup.
        [Test]
        public void UnTempsDAnnonceChangeChangeLaBorne()
        {
            int livre = reglagesDeLEnnemi.tempsDAnnonce;
            reglagesDeLEnnemi.tempsDAnnonce = livre + 1;
            var delais = Releve();
            var fautes = FautesDeLaReprise(delais, livre + 1);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
            Assert.That(delais.Min(), Is.GreaterThanOrEqualTo(livre + 1 - 1e-6));
            Assert.That(FautesDeLaReprise(delais, livre + 2), Is.Not.Empty, "une borne d'un temps plus loin décrit aussi le relevé : il ne distingue rien");
        }

        [Test]
        public void LeControleDeLaRepriseSaitEchouer()
        {
            Assert.That(FautesDeLaReprise(new double[0], 2), Is.Not.Empty, "un relevé vide passe");
            Assert.That(FautesDeLaReprise(new[] { 2.4, 1.6 }, 2), Has.Count.EqualTo(1), "un coup 1,6 temps après la reprise passe");
            Assert.That(FautesDeLaReprise(new[] { 2.0, 3.0, 2.5 }, 2), Is.Empty);
        }

        // Une image jouée par les entrées simulées : la pause lit les siennes, puis le héros les siennes.
        void ImageJouee()
        {
            pause.Traiter(pause.Entrees.Lire(temps.seuilDuStick));
            controle.JouerUneImage(1f / 60f);
        }

        // Reprendre par Espace ou le bouton sud (« Reprendre » choisie, valider), ou par un clic sur « Reprendre » : ni
        // dash ni attaque, à l'image de la reprise comme aux suivantes, tant que le bouton reste tenu. Relâché puis
        // pressé de nouveau, le même bouton fait bien dasher ou frapper : la preuve peut échouer.
        [TestCase("espace", ActionDuHeros.Dash)]
        [TestCase("sud", ActionDuHeros.Dash)]
        [TestCase("clic", ActionDuHeros.Attaque)]
        public void LaPressionQuiFermeLaPauseNEstPasUnGesteDuHeros(string moyen, ActionDuHeros geste)
        {
            controle.Entrees.Activer();
            pause.Entrees.Activer();
            Press(clavier.escapeKey);
            ImageJouee();
            Release(clavier.escapeKey);
            ImageJouee();
            Assert.That(pause.Ouvert, Is.True, "Échap n'ouvre pas la pause");
            Assert.That(pause.Ligne, Is.EqualTo(LigneDeLEcran.Reprendre));

            ButtonControl bouton = moyen == "espace" ? clavier.spaceKey : moyen == "sud" ? manette.buttonSouth : souris.leftButton;
            if (moyen == "clic")
            {
                var ligne = pause.RectDeLaLigne(LigneDeLEcran.Reprendre);
                Move(souris.position, RectTransformUtility.WorldToScreenPoint(null, ligne.TransformPoint(ligne.rect.center)));
            }
            Press(bouton);
            ImageJouee();
            Assert.That(pause.Ouvert, Is.False, moyen + " ne reprend pas");
            Assert.That(controle.EntreesCoupees, Is.False);
            Assert.That(gestes, Is.Empty, moyen + " qui ferme la pause fait aussi " + (gestes.Count > 0 ? gestes[0].Action.ToString() : ""));
            for (int i = 0; i < 30; i++)
            {
                InputSystem.Update();
                ImageJouee();
            }
            Assert.That(gestes, Is.Empty, moyen + " tenu après la reprise fait un geste");
            Release(bouton);
            ImageJouee();
            Assert.That(gestes, Is.Empty, "relâcher fait un geste");

            Press(bouton);
            ImageJouee();
            Assert.That(gestes.Select(g => g.Action), Is.EqualTo(new[] { geste }), moyen + " pressé pause fermée ne fait pas " + geste + " : le test ne prouve rien");
        }
    }
}
