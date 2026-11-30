using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le compteur du combo : il dit la valeur du combo et se cache tant qu'elle est nulle, se pose au point d'écran de
    // l'épaule du héros plus son décalage, suit le héros quand il bouge, et ne fabrique sa toile qu'une fois ; son mot
    // « combo » suit le nombre à l'écart du réglage et se cache avec lui. La rangée fixe, sous la jauge de l'ultime, se
    // voit même à combo nul, éteint une marque par temps sans geste juste, ne bouge pas tant que le combat est suspendu,
    // dit le prochain seuil, et sa géométrie se prouve avec la caméra de la scène. Le héros, le combo, un morceau dont le
    // test pose l'horloge audio et une caméra d'essai sont posés loin de l'arène et détruits après chaque test. Tous les
    // chiffres viennent des réglages livrés.
    public class CompteurDuComboTests
    {
        static readonly Vector3 AILLEURS = new Vector3(300, 0, 300);
        // Le temps du morceau où les gestes commencent : assez loin du départ pour que rien ne tombe avant.
        const int PREMIER_TEMPS = 8;
        const int POINTS_DU_CERCLE = 32;

        // Une horloge audio arrêtée, que le test pose où il veut.
        sealed class SourceAudioPosee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence { get; }
            public SourceAudioPosee(int frequence) { Frequence = frequence; }
        }

        // Une source qui ne joue rien : l'horloge ne se recale pas sur elle.
        sealed class SortieMuette : ISortieDuMorceau
        {
            public long Position => 0;
            public bool Joue => false;
            public void Programmer(AudioClip clip, double depart) { }
            public void Arreter() { }
        }

        ReglagesDuHeros reglagesDuHeros;
        ReglagesDuTemps temps;
        ReglagesDesCouches couches;
        ControleDuHeros controle;
        HorlogeDuMorceau horloge;
        SourceAudioPosee source;
        ComboDuHeros combo;
        CompteurDuCombo compteur;
        Camera vue;
        readonly List<GameObject> poses = new List<GameObject>();

        double DureeDUnTemps => 60.0 / temps.tempo;

        [SetUp]
        public void Preparer()
        {
            reglagesDuHeros = HerosTests.ReglageLivre();
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            couches = CouchesEnSceneTests.CouchesLivrees();

            controle = Poser(new GameObject("Héros d'essai")).AddComponent<ControleDuHeros>();
            controle.reglages = reglagesDuHeros;
            controle.Placer(AILLEURS + Vector3.up);

            var morceau = Poser(new GameObject("Morceau d'essai", typeof(AudioSource)));
            horloge = morceau.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.couches = couches;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            horloge.FabriqueDesSorties = (c, audio) => new SortieMuette();
            source = new SourceAudioPosee(48000) { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True);
            controle.horloge = horloge;

            vue = Poser(new GameObject("Caméra d'essai")).AddComponent<Camera>();
            vue.transform.position = controle.transform.position + new Vector3(0, 12, -12);
            vue.transform.LookAt(controle.transform);

            combo = Poser(new GameObject("Combo d'essai")).AddComponent<ComboDuHeros>();
            combo.heros = controle;
            combo.horloge = horloge;
            combo.reglages = couches;
            combo.Brancher();

            compteur = Poser(new GameObject("Compteur d'essai")).AddComponent<CompteurDuCombo>();
            compteur.combo = combo;
            compteur.heros = controle;
            compteur.vue = vue;
            compteur.Fabriquer();
        }

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in poses)
                if (objet != null) Object.DestroyImmediate(objet);
            poses.Clear();
            Object.DestroyImmediate(reglagesDuHeros);
            Object.DestroyImmediate(temps);
            Object.DestroyImmediate(couches);
        }

        // Pose l'horloge audio `ecartMs` après le temps `t` du morceau, puis lit le combo et le compteur, dans l'ordre d'une
        // image.
        void Image(double t, double ecartMs = 10)
        {
            source.TempsDsp = horloge.Depart + t * DureeDUnTemps + ecartMs / 1000;
            combo.Actualiser();
            compteur.Actualiser();
        }

        // `n` dashs pressés pile sur le temps, à partir du temps `premier`, chacun mené jusqu'au bout : rend le temps du
        // dernier.
        long GestesJustes(int n, long premier = PREMIER_TEMPS)
        {
            int avant = combo.Valeur;
            for (int i = 0; i < n; i++)
            {
                source.TempsDsp = horloge.Depart + (premier + i) * DureeDUnTemps;
                Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True, "le dash ne part pas");
                controle.Avancer(reglagesDuHeros.dureeDuDash * 2);
                combo.Actualiser();
                compteur.Actualiser();
            }
            Assert.That(combo.Valeur, Is.EqualTo(avant + n), "les dashs ne sont pas tous jugés sur le temps : le test ne prouve rien");
            return premier + n - 1;
        }

        GameObject Poser(GameObject objet)
        {
            poses.Add(objet);
            return objet;
        }

        void Monter(int gestes)
        {
            for (int i = 0; i < gestes; i++) combo.Combo.GesteJuste(i, i);
        }

        // Le point d'écran où le nombre doit se poser : l'épaule du héros, vue par la caméra, plus le décalage.
        Vector2 Attendu()
        {
            var point = vue.WorldToScreenPoint(controle.transform.position + Vector3.up * couches.hauteurDuCompteur);
            return new Vector2(point.x, point.y) + couches.decalageDuCompteur;
        }

        [Test]
        public void AComboNulLeCompteurEstCache()
        {
            compteur.Actualiser();

            Assert.That(combo.Valeur, Is.EqualTo(0));
            Assert.That(compteur.Visible, Is.False);
            Assert.That(compteur.Texte, Is.Empty);
        }

        [Test]
        public void LeNombreAfficheSuitLeCombo()
        {
            Monter(7);
            compteur.Actualiser();
            Assert.That(compteur.Visible, Is.True);
            Assert.That(compteur.Texte, Is.EqualTo("7"));

            Monter(5);
            compteur.Actualiser();
            Assert.That(compteur.Texte, Is.EqualTo("12"));

            combo.RecevoirUnCoup();
            compteur.Actualiser();
            Assert.That(compteur.Texte, Is.EqualTo((12 - couches.chuteSurUnCoup).ToString()), "un coup reçu ne fait pas retomber le compteur");
        }

        [Test]
        public void LeCompteurSePoseAuDessusDeLEpauleDuHeros()
        {
            Monter(3);
            compteur.Actualiser();

            Assert.That(compteur.PositionALEcran.x, Is.EqualTo(Attendu().x).Within(1e-3));
            Assert.That(compteur.PositionALEcran.y, Is.EqualTo(Attendu().y).Within(1e-3));
            var pose = compteur.Affichage.rectTransform.anchoredPosition * compteur.Toile.scaleFactor;
            Assert.That(pose.x, Is.EqualTo(Attendu().x).Within(1e-3), "le nombre n'est pas posé à son point d'écran");
            Assert.That(pose.y, Is.EqualTo(Attendu().y).Within(1e-3));
            var pieds = vue.WorldToScreenPoint(controle.transform.position);
            Assert.That(compteur.PositionALEcran.y, Is.GreaterThan(pieds.y), "le compteur n'est pas au-dessus du héros");
        }

        [Test]
        public void LeCompteurSuitLeHerosALEcran()
        {
            Monter(3);
            compteur.Actualiser();
            var avant = compteur.PositionALEcran;

            controle.Placer(controle.transform.position + Vector3.right * 2);
            compteur.Actualiser();
            var droite = compteur.PositionALEcran;
            Assert.That(droite.x, Is.GreaterThan(avant.x), "le héros va à droite, le compteur ne le suit pas");
            Assert.That(droite.x, Is.EqualTo(Attendu().x).Within(1e-3));

            controle.Placer(controle.transform.position + Vector3.forward * 2);
            compteur.Actualiser();
            Assert.That(compteur.PositionALEcran.y, Is.GreaterThan(droite.y), "le héros monte à l'écran, le compteur ne le suit pas");
            Assert.That(compteur.PositionALEcran.y, Is.EqualTo(Attendu().y).Within(1e-3));
        }

        [Test]
        public void DerriereLaCameraLeCompteurSeCache()
        {
            Monter(3);
            vue.transform.position = controle.transform.position + new Vector3(0, 0, 5);
            vue.transform.rotation = Quaternion.LookRotation(Vector3.forward);
            compteur.Actualiser();

            Assert.That(compteur.Visible, Is.False);
        }

        [Test]
        public void LeTexteNeSeReecritQueQuandLeComboChange()
        {
            Monter(5);
            compteur.Actualiser();
            string avant = compteur.Affichage.text;
            for (int i = 0; i < 10; i++) compteur.Actualiser();
            Assert.That(compteur.Affichage.text, Is.SameAs(avant), "le texte est refait aux images où le combo ne bouge pas");

            Monter(1);
            compteur.Actualiser();
            Assert.That(compteur.Texte, Is.EqualTo("6"));
        }

        [Test]
        public void LaToileNEstFabriqueeQuUneFois()
        {
            var toile = compteur.Toile;
            compteur.Fabriquer();
            compteur.Actualiser();

            Assert.That(toile, Is.Not.Null);
            Assert.That(compteur.Toile, Is.SameAs(toile));
            Assert.That(compteur.GetComponentsInChildren<Canvas>(true), Has.Length.EqualTo(1));
            Assert.That(toile.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
        }

        [Test]
        public void LeNombreALaCouleurEtLaTailleDuReglage()
        {
            Assert.That(compteur.Couleur, Is.EqualTo(couches.couleurDuCompteur));
            Assert.That(compteur.Affichage.fontSize, Is.EqualTo(couches.tailleDuCompteur));
        }

        // Le point où le mot doit se poser : à la fin du nombre, plus l'écart du réglage, sur la même ligne.
        Vector2 MotAttendu()
        {
            var nombre = compteur.Affichage.rectTransform.anchoredPosition;
            return new Vector2(nombre.x + compteur.Affichage.preferredWidth + couches.ecartDuMotCombo, nombre.y);
        }

        [Test]
        public void LeMotComboEstFabriqueAvecLeNombreEtPorteLeReglage()
        {
            Assert.That(couches.tailleDuMotCombo, Is.GreaterThan(0), "la taille du mot n'est pas réglée");
            Assert.That(couches.ecartDuMotCombo, Is.GreaterThan(0), "l'écart du mot n'est pas réglé");
            var mot = compteur.Mot;
            Assert.That(mot, Is.Not.Null, "Fabriquer() ne fabrique pas le mot « combo »");
            Assert.That(mot.text, Is.EqualTo("combo"));
            Assert.That(mot.transform.parent, Is.EqualTo(compteur.Toile.transform), "le mot n'est pas sur la toile du compteur");
            Assert.That(mot, Is.Not.SameAs(compteur.Affichage), "le mot est le nombre lui-même");
            Assert.That(mot.fontSize, Is.EqualTo(couches.tailleDuMotCombo), "la taille du mot ne vient pas du réglage");
            Assert.That(mot.color, Is.EqualTo(couches.couleurDuMotCombo), "la couleur du mot ne vient pas du réglage");
            Assert.That(mot.raycastTarget, Is.False, "le mot reçoit des clics");
            Assert.That(compteur.Affichage.text, Is.Not.EqualTo("combo"), "le nombre porte le mot : il ne se lirait plus comme un nombre");
        }

        [Test]
        public void LeMotComboSuitLeNombreAvecLEcartDuReglage()
        {
            Monter(7);
            compteur.Actualiser();
            var attendu = MotAttendu();
            var pose = compteur.Mot.rectTransform.anchoredPosition;
            Assert.That(pose.x, Is.EqualTo(attendu.x).Within(1e-3), "le mot n'est pas à la fin du nombre plus l'écart du réglage");
            Assert.That(pose.y, Is.EqualTo(attendu.y).Within(1e-3), "le mot n'est pas sur la ligne du nombre");
            Assert.That(compteur.Mot.alignment, Is.EqualTo(compteur.Affichage.alignment), "le mot et le nombre ne s'alignent pas pareil");

            couches.ecartDuMotCombo += 9;
            compteur.Actualiser();
            Assert.That(compteur.Mot.rectTransform.anchoredPosition.x, Is.EqualTo(MotAttendu().x).Within(1e-3), "l'écart du réglage ne déplace pas le mot");

            controle.Placer(controle.transform.position + Vector3.right * 2);
            compteur.Actualiser();
            Assert.That(compteur.Mot.rectTransform.anchoredPosition.x, Is.EqualTo(MotAttendu().x).Within(1e-3), "le mot ne suit pas le nombre quand le héros bouge");
        }

        [Test]
        public void LeMotComboSeDecaleQuandLeNombreSAllonge()
        {
            Monter(7);
            compteur.Actualiser();
            float unChiffre = compteur.Mot.rectTransform.anchoredPosition.x;
            Monter(5);
            compteur.Actualiser();
            Assert.That(compteur.Texte, Is.EqualTo("12"));
            Assert.That(compteur.Mot.rectTransform.anchoredPosition.x, Is.GreaterThan(unChiffre), "le mot ne s'écarte pas quand le nombre prend un chiffre de plus");
            Assert.That(compteur.Mot.rectTransform.anchoredPosition.x, Is.EqualTo(MotAttendu().x).Within(1e-3));
        }

        [Test]
        public void LeMotComboSeCacheAvecLeNombreAZero()
        {
            compteur.Actualiser();
            Assert.That(combo.Valeur, Is.EqualTo(0));
            Assert.That(compteur.Visible, Is.False);
            Assert.That(compteur.MotVisible, Is.False, "le mot « combo » reste affiché à combo nul");

            Monter(3);
            compteur.Actualiser();
            Assert.That(compteur.Visible, Is.True);
            Assert.That(compteur.MotVisible, Is.True, "le mot « combo » ne se montre pas avec le nombre");

            combo.RecevoirUnCoup();
            compteur.Actualiser();
            Assert.That(combo.Valeur, Is.EqualTo(0), "un coup reçu ne ramène pas le combo à zéro : le test ne prouve rien");
            Assert.That(compteur.MotVisible, Is.False, "le mot reste après la chute du combo à zéro");
        }

        [Test]
        public void DerriereLaCameraLeMotComboSeCacheAvecLeNombre()
        {
            Monter(3);
            vue.transform.position = controle.transform.position + new Vector3(0, 0, 5);
            vue.transform.rotation = Quaternion.LookRotation(Vector3.forward);
            compteur.Actualiser();
            Assert.That(compteur.Visible, Is.False);
            Assert.That(compteur.MotVisible, Is.False, "le mot « combo » reste affiché quand le héros est derrière la caméra");
        }

        [Test]
        public void LeMotComboALaCouleurFroideDuReglageLivre()
        {
            var couleur = couches.couleurDuMotCombo;
            Assert.That(couleur.a, Is.GreaterThan(0), "la couleur du mot est invisible");
            Assert.That(couleur.b, Is.GreaterThan(couleur.r), "la couleur du mot n'est pas froide : " + couleur);
            Assert.That(couleur.r, Is.LessThan(Mathf.Max(couleur.g, couleur.b)), "le rouge domine la couleur du mot, qui est celle du danger : " + couleur);
        }

        [Test]
        public void LeNombreGardeSonTexteSaPositionEtSaCouleurAvecLeMot()
        {
            Monter(4);
            compteur.Actualiser();
            Assert.That(compteur.Texte, Is.EqualTo("4"), "le nombre ne dit plus que la valeur du combo");
            Assert.That(compteur.PositionALEcran.x, Is.EqualTo(Attendu().x).Within(1e-3), "le mot déplace le nombre");
            Assert.That(compteur.Couleur, Is.EqualTo(couches.couleurDuCompteur));
        }

        // ------------------------------- la rangée fixe

        // Les marques allumées sont les premières, de gauche à droite : le nombre allumé se lit d'un coup d'œil.
        void VerifierLesMarques(int allumees, string quand)
        {
            Assert.That(compteur.Marques, Has.Count.EqualTo(couches.tempsAvantLErosion), "il n'y a pas une marque par temps du délai de l'érosion");
            Assert.That(compteur.MarquesAllumees, Is.EqualTo(allumees), "marques allumées " + quand);
            for (int i = 0; i < compteur.Marques.Count; i++)
                Assert.That(compteur.Marques[i].color, Is.EqualTo(i < allumees ? couches.couleurDUneMarqueAllumee : couches.couleurDUneMarqueEteinte),
                    "la marque " + i + " n'a pas sa couleur " + quand);
        }

        [Test]
        public void AComboNulLaRangeeFixeSeVoitEtDitComboZero()
        {
            compteur.Actualiser();

            Assert.That(combo.Valeur, Is.EqualTo(0));
            Assert.That(compteur.RangeeVisible, Is.True, "la rangée fixe se cache à combo nul");
            Assert.That(compteur.TexteFixe.text, Is.EqualTo("Combo 0"));
            Assert.That(compteur.TexteFixe.color.a, Is.GreaterThan(0), "« Combo 0 » est transparent");
            VerifierLesMarques(0, "à combo nul : rien ne s'érode");
            Assert.That(compteur.Seuil.text, Is.EqualTo("prochaine couche à " + couches.seuils[1]));
            Assert.That(compteur.Visible, Is.False, "le nombre au-dessus du héros se montre à combo nul");
        }

        [Test]
        public void UnGesteJusteAllumeToutesLesMarquesPuisUneSEteintParTempsSansGesteJuste()
        {
            Assert.That(couches.tempsAvantLErosion, Is.GreaterThan(1), "un délai d'un seul temps ne montrerait pas les marques s'éteindre une à une");
            long dernier = GestesJustes(1);
            Assert.That(compteur.TexteFixe.text, Is.EqualTo("Combo 1"));
            VerifierLesMarques(couches.tempsAvantLErosion, "juste après un geste juste");

            for (int k = 0; k <= couches.tempsAvantLErosion; k++)
            {
                Image(dernier + k);
                Assert.That(combo.Valeur, Is.EqualTo(1), k + " temps après le geste, le délai n'est pas fini");
                VerifierLesMarques(couches.tempsAvantLErosion - k, k + " temps après le dernier geste juste");
            }
            Image(dernier + couches.tempsAvantLErosion + 1);
            Assert.That(combo.Valeur, Is.EqualTo(Math.Max(0, 1 - couches.erosionParTemps)), "les marques éteintes, le combo ne s'érode pas");
            VerifierLesMarques(0, "pendant l'érosion");
            Assert.That(compteur.TexteFixe.text, Is.EqualTo("Combo " + combo.Valeur));
            Assert.That(compteur.RangeeVisible, Is.True);
        }

        [Test]
        public void UnNouveauGesteJusteRallumeToutesLesMarques()
        {
            long dernier = GestesJustes(3);
            Image(dernier + 2);
            VerifierLesMarques(couches.tempsAvantLErosion - 2, "deux temps après le geste");
            GestesJustes(1, dernier + 3);
            VerifierLesMarques(couches.tempsAvantLErosion, "après un nouveau geste juste");
            Assert.That(compteur.TexteFixe.text, Is.EqualTo("Combo 4"));
        }

        // Combat suspendu pendant 60 s d'horloge audio, lue image par image : le nombre et les marques ne bougent pas, et à
        // la reprise ils sont ceux d'avant.
        [Test]
        public void CombatSuspenduLeNombreEtLesMarquesSontLesMemesALaReprise()
        {
            const int GESTES = 3;
            const int TEMPS_AVANT_LA_PAUSE = 1;
            Assert.That(TEMPS_AVANT_LA_PAUSE, Is.LessThan(couches.tempsAvantLErosion));
            long dernier = GestesJustes(GESTES);
            Image(dernier + TEMPS_AVANT_LA_PAUSE);
            int allumees = couches.tempsAvantLErosion - TEMPS_AVANT_LA_PAUSE;
            VerifierLesMarques(allumees, "avant la pause");

            controle.SuspendreLeCombat(true);
            int tempsDeLaPause = (int)Math.Round(60 / DureeDUnTemps);
            for (int t = 0; t <= tempsDeLaPause * 2; t++)
            {
                Image(dernier + TEMPS_AVANT_LA_PAUSE + t / 2.0);
                Assert.That(compteur.TexteFixe.text, Is.EqualTo("Combo " + GESTES), "le combo bouge pendant la pause, au temps " + t / 2.0);
                Assert.That(compteur.MarquesAllumees, Is.EqualTo(allumees), "les marques bougent pendant la pause, au temps " + t / 2.0);
            }

            controle.SuspendreLeCombat(false);
            Image(dernier + TEMPS_AVANT_LA_PAUSE + tempsDeLaPause);
            Assert.That(compteur.TexteFixe.text, Is.EqualTo("Combo " + GESTES), "la reprise change le combo");
            VerifierLesMarques(allumees, "à la reprise");
        }

        // Le même temps sans suspendre le combat vide le combo et éteint les marques : la preuve du gel peut échouer.
        [Test]
        public void LeMemeTempsSansPauseVideLeComboEtEteintLesMarques()
        {
            long dernier = GestesJustes(3);
            int tempsDeLaPause = (int)Math.Round(60 / DureeDUnTemps);
            for (int t = 0; t <= tempsDeLaPause * 2; t++) Image(dernier + 1 + t / 2.0);
            Assert.That(combo.Valeur, Is.EqualTo(0), "soixante secondes sans geste juste ne vident pas le combo");
            Assert.That(compteur.TexteFixe.text, Is.EqualTo("Combo 0"));
            VerifierLesMarques(0, "le combo vidé");
            Assert.That(compteur.RangeeVisible, Is.True);
        }

        // Le prochain seuil est le premier des couches disponibles au-dessus du combo ; au-delà du dernier, toutes sont
        // ouvertes.
        [Test]
        public void LaRangeeDitLeProchainSeuilDesCouchesDisponibles()
        {
            Assert.That(couches.couchesDisponibles, Is.GreaterThanOrEqualTo(3), "il faut trois couches disponibles pour voir le seuil avancer");
            Monter(couches.seuils[1]);
            compteur.Actualiser();
            Assert.That(compteur.Seuil.text, Is.EqualTo("prochaine couche à " + couches.seuils[2]), "au seuil de la deuxième couche");

            int dernier = couches.seuils[couches.couchesDisponibles - 1];
            Monter(dernier - combo.Valeur);
            compteur.Actualiser();
            Assert.That(combo.Valeur, Is.EqualTo(dernier));
            Assert.That(compteur.Seuil.text, Is.EqualTo(CompteurDuCombo.TOUTES_LES_COUCHES));

            // Le plafond borne le seuil annoncé : une couche au-delà ne s'ouvre pas.
            couches.couchesDisponibles = 2;
            Assert.That(CompteurDuCombo.PhraseDuSeuil(couches, couches.seuils[1]), Is.EqualTo(CompteurDuCombo.TOUTES_LES_COUCHES), "le seuil annoncé ignore le plafond");
            Assert.That(CompteurDuCombo.PhraseDuSeuil(couches, 0), Is.EqualTo("prochaine couche à " + couches.seuils[1]));
        }

        [Test]
        public void LesTextesEtLesMarquesDeLaRangeePortentLeReglage()
        {
            Assert.That(compteur.TexteFixe.fontSize, Is.EqualTo(couches.tailleDuTexteDuCombo));
            Assert.That(compteur.TexteFixe.color, Is.EqualTo(couches.couleurDuTexteDuCombo));
            Assert.That(compteur.Seuil.fontSize, Is.EqualTo(couches.tailleDuSeuil));
            Assert.That(compteur.Seuil.color, Is.EqualTo(couches.couleurDuSeuil));
            Assert.That(couches.couleurDUneMarqueAllumee, Is.Not.EqualTo(couches.couleurDUneMarqueEteinte), "une marque allumée ne se distingue pas d'une éteinte");
            foreach (var marque in compteur.Marques)
            {
                Assert.That(marque.rectTransform.sizeDelta, Is.EqualTo(new Vector2(couches.tailleDUneMarqueDuCombo, couches.tailleDUneMarqueDuCombo)));
                Assert.That(marque.raycastTarget, Is.False, "une marque reçoit des clics");
                Assert.That(marque.transform.parent, Is.EqualTo(compteur.Toile.transform));
            }
            Assert.That(compteur.TexteFixe.raycastTarget || compteur.Seuil.raycastTarget, Is.False, "un texte de la rangée reçoit des clics");
        }

        // Chaque élément de la rangée tient dans son rectangle : le coin haut gauche à la marge et sous l'ultime, les marques
        // centrées sur la hauteur de la rangée, la phrase du seuil finissant au bord droit, et les textes les plus longs
        // tiennent dans leur place réservée.
        [Test]
        public void LaRangeeEstPoseeDansSonRectangleEtSesTextesYTiennent()
        {
            const float H = 900;
            var rect = CompteurDuCombo.RectangleDeLaRangee(reglagesDuHeros, couches, H);
            float haut = H - rect.yMax;
            Assert.That(haut, Is.EqualTo(JaugeDeLUltime.Haut(reglagesDuHeros) + reglagesDuHeros.tailleDUnCran + couches.ecartSousLUltime).Within(1e-3));

            var texte = compteur.TexteFixe.rectTransform;
            Assert.That(texte.anchoredPosition.x, Is.EqualTo(rect.xMin).Within(1e-3), "« Combo n » n'est pas à la marge de la jauge");
            Assert.That(-texte.anchoredPosition.y, Is.EqualTo(haut).Within(1e-3), "« Combo n » n'est pas sous la jauge de l'ultime");
            var seuil = compteur.Seuil.rectTransform;
            Assert.That(seuil.anchoredPosition.x + seuil.sizeDelta.x, Is.EqualTo(rect.xMax).Within(1e-3), "la phrase du seuil ne finit pas au bord du rectangle");
            float finDesMarques = compteur.Marques.Max(m => m.rectTransform.anchoredPosition.x + m.rectTransform.sizeDelta.x);
            Assert.That(seuil.anchoredPosition.x, Is.GreaterThan(finDesMarques), "la phrase du seuil passe sur les marques");
            Assert.That(compteur.Marques.Min(m => m.rectTransform.anchoredPosition.x), Is.GreaterThanOrEqualTo(texte.anchoredPosition.x + texte.sizeDelta.x - 1e-3f), "les marques passent sur « Combo n »");
            foreach (var marque in compteur.Marques)
            {
                float hautDeLaMarque = -marque.rectTransform.anchoredPosition.y;
                Assert.That(hautDeLaMarque, Is.GreaterThanOrEqualTo(haut - 1e-3f));
                Assert.That(hautDeLaMarque + marque.rectTransform.sizeDelta.y, Is.LessThanOrEqualTo(haut + couches.hauteurDeLaRangeeDuCombo + 1e-3f), marque.name + " sort de la rangée");
            }

            compteur.TexteFixe.text = string.Format(CompteurDuCombo.TEXTE_FIXE, couches.comboMaximal);
            Assert.That(compteur.TexteFixe.preferredWidth, Is.LessThanOrEqualTo(couches.largeurDuTexteDuCombo), "« " + compteur.TexteFixe.text + " » déborde de sa place");
            Assert.That(compteur.TexteFixe.preferredHeight, Is.LessThanOrEqualTo(couches.hauteurDeLaRangeeDuCombo), "« Combo n » est plus haut que la rangée");
            var phrases = new List<string> { CompteurDuCombo.TOUTES_LES_COUCHES };
            phrases.AddRange(couches.seuils.Select(s => string.Format(CompteurDuCombo.PROCHAINE_COUCHE, s)));
            foreach (var phrase in phrases)
            {
                compteur.Seuil.text = phrase;
                Assert.That(compteur.Seuil.preferredWidth, Is.LessThanOrEqualTo(couches.largeurDuSeuil), "« " + phrase + " » déborde de sa place");
                Assert.That(compteur.Seuil.preferredHeight, Is.LessThanOrEqualTo(couches.hauteurDeLaRangeeDuCombo), "« " + phrase + " » est plus haute que la rangée");
            }
        }

        // ------------------------------- la géométrie de la rangée, avec la caméra de la scène

        static void DansLaScene(Action<Scene> verifier)
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            Assert.That(scenes, Is.Not.Empty, "aucune scène au build");
            bool dejaOuverte = SceneManager.GetSceneByPath(scenes[0]).isLoaded;
            var scene = dejaOuverte ? SceneManager.GetSceneByPath(scenes[0]) : EditorSceneManager.OpenScene(scenes[0], OpenSceneMode.Additive);
            try
            {
                verifier(scene);
            }
            finally
            {
                if (!dejaOuverte) EditorSceneManager.CloseScene(scene, true);
            }
        }

        static T Premier<T>(Scene scene) where T : Component
        {
            var trouves = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<T>(true)).ToArray();
            Assert.That(trouves, Is.Not.Empty, "la scène n'a pas de " + typeof(T).Name);
            return trouves[0];
        }

        // Le pivot du héros de la scène à l'écran, et les points à surveiller autour de lui : les pieds, la tête, puis le
        // cercle de `rayon` mètres sur le sol autour de ses pieds.
        static (Vector2 pivot, List<Vector2> autour) PointsAutourDuHeros(Camera camera, ControleDuHeros heros, float rayon, int largeur, int hauteur)
        {
            var corps = heros.Corps;
            var pivot = heros.transform.position;
            var pieds = pivot + Vector3.up * (corps.center.y - corps.height / 2);
            var tete = pivot + Vector3.up * (corps.center.y + corps.height / 2);
            var autour = new List<Vector2>
            {
                PanneauDesCommandes.PointALEcran(camera, largeur, hauteur, pieds),
                PanneauDesCommandes.PointALEcran(camera, largeur, hauteur, tete),
            };
            for (int i = 0; i < POINTS_DU_CERCLE; i++)
            {
                float angle = i * 2 * Mathf.PI / POINTS_DU_CERCLE;
                autour.Add(PanneauDesCommandes.PointALEcran(camera, largeur, hauteur, pieds + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * rayon));
            }
            return (PanneauDesCommandes.PointALEcran(camera, largeur, hauteur, pivot), autour);
        }

        // Les rectangles des autres écrans du coin haut, en pixels d'écran depuis le coin bas gauche, sur un écran de
        // `largeur` × `hauteur` : la jauge de vie (son mot et ses marques), la jauge de l'ultime (son mot, ses crans et
        // son mot « prêt »), et le bandeau.
        static List<(string nom, Rect zone)> ZonesDuHaut(ReglagesDuHeros r, int largeur, int hauteur)
        {
            float finDeLaVie = r.margeDeLaJauge + r.largeurDuMotVie + r.ecartDuMotVie + r.pointsDeVie * r.tailleDUneMarque + (r.pointsDeVie - 1) * r.ecartEntreLesMarques;
            float debutDesCrans = r.margeDeLaJauge + Mathf.Max(r.largeurDuMotUltime, r.largeurDuMotVie) + r.ecartDuMotVie;
            float finDeLUltime = debutDesCrans + r.chargeMaximaleDeLUltime * (r.tailleDUnCran + r.ecartEntreLesCrans) + r.ecartDuMotVie - r.ecartEntreLesCrans + r.largeurDuMotUltime;
            float hautDeLUltime = JaugeDeLUltime.Haut(r);
            return new List<(string nom, Rect zone)>
            {
                ("la Vie", new Rect(r.margeDeLaJauge, hauteur - r.margeDeLaJauge - r.tailleDUneMarque, finDeLaVie - r.margeDeLaJauge, r.tailleDUneMarque)),
                ("l'Ultime", new Rect(r.margeDeLaJauge, hauteur - hautDeLUltime - r.tailleDUnCran, finDeLUltime - r.margeDeLaJauge, r.tailleDUnCran)),
                ("le bandeau", BandeauDeLArene.Rectangle(r, largeur, hauteur)),
            };
        }

        // Ce que la rangée couvre : un autre écran du coin haut qu'elle chevauche, le héros ou un point du disque de sol,
        // ou l'écran qu'elle dépasse.
        static List<string> FautesDeLaRangee(Rect rangee, IEnumerable<(string nom, Rect zone)> zones, Vector2 pivot, IReadOnlyList<Vector2> autour, int largeur, int hauteur)
        {
            var fautes = new List<string>();
            foreach (var (nom, zone) in zones)
                if (rangee.Overlaps(zone)) fautes.Add("la rangée " + rangee + " passe sur " + nom + " " + zone);
            if (rangee.xMin < 0 || rangee.yMin < 0 || rangee.xMax > largeur || rangee.yMax > hauteur) fautes.Add("la rangée " + rangee + " sort de l'écran");
            fautes.AddRange(PanneauDesCommandes.Fautes(rangee, pivot, autour));
            return fautes;
        }

        [TestCase(1280, 720, TestName = "LaRangeeFixeNeCouvreRien_1280x720")]
        [TestCase(1600, 900, TestName = "LaRangeeFixeNeCouvreRien_1600x900")]
        [TestCase(1920, 1080, TestName = "LaRangeeFixeNeCouvreRien_1920x1080")]
        [TestCase(1280, 800, TestName = "LaRangeeFixeNeCouvreRien_1280x800_SteamDeck")]
        public void LaRangeeFixeNeCouvreNiLeHerosNiLeDisqueNiLesJaugesNiLeBandeau(int largeur, int hauteur)
        {
            var ennemi = AssetDatabase.LoadAssetAtPath<ReglagesDeLEnnemi>(EnnemiTests.CHEMIN_DU_REGLAGE);
            Assert.That(ennemi, Is.Not.Null, "le réglage de l'ennemi n'est pas à " + EnnemiTests.CHEMIN_DU_REGLAGE);
            DansLaScene(scene =>
            {
                var camera = Premier<Camera>(scene);
                var heros = Premier<ControleDuHeros>(scene);
                var (pivot, autour) = PointsAutourDuHeros(camera, heros, PanneauDesCommandes.BorneDuSol(ennemi, heros.Corps.radius), largeur, hauteur);
                Assert.That(pivot.x, Is.InRange(largeur / 3f, largeur * 2 / 3f), "le héros n'est pas au tiers central de la largeur : la projection est fausse");
                Assert.That(pivot.y, Is.InRange(hauteur / 3f, hauteur * 2 / 3f), "le héros n'est pas au tiers central de la hauteur : la projection est fausse");

                var rangee = CompteurDuCombo.RectangleDeLaRangee(reglagesDuHeros, couches, hauteur);
                Assert.That(rangee.width, Is.GreaterThan(0), "la rangée n'a pas de largeur : la preuve ne prouve rien");
                var fautes = FautesDeLaRangee(rangee, ZonesDuHaut(reglagesDuHeros, largeur, hauteur), pivot, autour, largeur, hauteur);
                Assert.That(fautes, Is.Empty, "à " + largeur + " × " + hauteur + " :\n" + string.Join("\n", fautes));
            });
        }

        // Une rangée remontée d'un cran passe sur l'Ultime, et une rangée descendue jusqu'au héros couvre le disque : le
        // contrôle sait échouer.
        [Test]
        public void UneRangeePoseeSurLUltimeOuSurLeHerosEstVueFautive()
        {
            var ennemi = AssetDatabase.LoadAssetAtPath<ReglagesDeLEnnemi>(EnnemiTests.CHEMIN_DU_REGLAGE);
            DansLaScene(scene =>
            {
                var camera = Premier<Camera>(scene);
                var heros = Premier<ControleDuHeros>(scene);
                var (pivot, autour) = PointsAutourDuHeros(camera, heros, PanneauDesCommandes.BorneDuSol(ennemi, heros.Corps.radius), 1280, 720);
                var zones = ZonesDuHaut(reglagesDuHeros, 1280, 720);

                couches.ecartSousLUltime = -reglagesDuHeros.tailleDUnCran;
                var surLUltime = FautesDeLaRangee(CompteurDuCombo.RectangleDeLaRangee(reglagesDuHeros, couches, 720), zones, pivot, autour, 1280, 720);
                Assert.That(surLUltime.Any(f => f.Contains("l'Ultime")), Is.True, "une rangée posée sur l'Ultime n'est pas vue : " + string.Join("\n", surLUltime));

                couches.ecartSousLUltime = 720 / 2f - JaugeDeLUltime.Haut(reglagesDuHeros);
                couches.largeurDuSeuil = 1280 / 2f;
                var surLeHeros = FautesDeLaRangee(CompteurDuCombo.RectangleDeLaRangee(reglagesDuHeros, couches, 720), zones, pivot, autour, 1280, 720);
                Assert.That(surLeHeros.Count(f => f.Contains("cercle") || f.Contains("héros")), Is.GreaterThan(0), "une rangée descendue jusqu'au héros ne couvre rien : " + string.Join("\n", surLeHeros));
            });
        }
    }
}
