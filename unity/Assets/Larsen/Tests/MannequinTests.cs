using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le nom écrit au-dessus du mannequin avant le premier coup, qui se tait au premier coup (son chiffre le remplace,
    // comme sur toute cible), ce qu'il retient de chaque coup (le compte, ce qu'a valu le dernier, s'il était sur le temps),
    // la toile fabriquée une fois (jamais en édition), sous la pause et sans entrée, et la relance qui remet les compteurs
    // à zéro et le nom.
    // Le héros, le mannequin et le morceau sont posés loin de l'arène, avec une horloge audio posée là où le test la
    // veut, et détruits après chaque test. Tous les chiffres viennent des réglages livrés.
    public class MannequinTests
    {
        static readonly Vector3 AILLEURS = new Vector3(-300, 0, 300);
        // Le temps du morceau où les gestes se jouent : assez loin du départ pour que rien ne tombe avant.
        const int TEMPS_VISE = 8;
        // Le pas que le test donne au héros jusqu'au coup : une fraction de la durée du coup.
        const int PAS_PAR_COUP = 5;
        const int PAS_MAX = 400;
        // Des dégâts d'essai pour les coups donnés sans passer par le héros.
        const float DEGATS_D_ESSAI = 10;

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
        readonly List<GameObject> poses = new List<GameObject>();
        readonly List<GameObject> eteintes = new List<GameObject>();

        float Pas => reglages.suiteDeLAttaque[0].coup / PAS_PAR_COUP;
        double DureeDUnTemps => 60.0 / temps.tempo;
        double DemiTempsMs => DureeDUnTemps * 1000 / 2;
        float DegatsSurLeTemps => reglages.suiteDeLAttaque[0].degats * (1 + temps.bonusDeDegats);

        [SetUp]
        public void Preparer()
        {
            reglages = HerosTests.ReglageLivre();
            temps = HorlogeDuMorceauTests.ReglagesLivres();

            var objet = Poser(new GameObject("Héros d'essai"));
            controle = objet.AddComponent<ControleDuHeros>();
            controle.reglages = reglages;
            controle.Placer(AILLEURS + Vector3.up);

            var corps = Poser(GameObject.CreatePrimitive(PrimitiveType.Cylinder));
            corps.name = "Mannequin d'essai";
            mannequin = corps.AddComponent<Mannequin>();
            mannequin.reglages = reglages;
            Physics.SyncTransforms();
            // De centre à centre : à mi-chemin entre le contact des deux corps et le bout de la portée du coup.
            float distance = (controle.Corps.radius + mannequin.Rayon + reglages.suiteDeLAttaque[0].portee + mannequin.Rayon) / 2;
            corps.transform.position = controle.transform.position + Vector3.forward * distance;
            Physics.SyncTransforms();

            var morceau = Poser(new GameObject("Morceau d'essai", typeof(AudioSource)));
            horloge = morceau.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            source = new SourceAudioPosee(48000) { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True);
            controle.horloge = horloge;
        }

        [TearDown]
        public void Ranger()
        {
            essai?.Dispose();
            essai = null;
            if (reglagesDeLaSalle != null) Object.DestroyImmediate(reglagesDeLaSalle);
            foreach (var objet in poses)
                if (objet != null) Object.DestroyImmediate(objet);
            poses.Clear();
            foreach (var objet in eteintes)
                if (objet != null) objet.SetActive(true);
            eteintes.Clear();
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

        // Éteint les caméras principales de la scène ouverte, le temps du test : l'essai ne voit que celles qu'il pose.
        void EteindreLesCamerasPrincipales()
        {
            foreach (var objet in GameObject.FindGameObjectsWithTag("MainCamera"))
            {
                objet.SetActive(false);
                eteintes.Add(objet);
            }
            Assert.That(Camera.main, Is.Null, "une caméra principale reste allumée");
        }

        // Le héros attaque, puis avance jusqu'au coup qui touche le mannequin, puis jusqu'à sa récupération ; rend le coup
        // de la suite parti. Deux attaques rapprochées enchaînent les coups de la suite : chacun a ses dégâts.
        AttaqueDuHeros FrapperPuisRecuperer()
        {
            var vers = mannequin.transform.position - controle.transform.position;
            Assert.That(controle.Commander(ActionDuHeros.Attaque, new Vector2(vers.x, vers.z)), Is.True);
            var coup = controle.Automate.AttaqueEnCours;
            int avant = mannequin.CoupsRecus;
            for (int pas = 0; mannequin.CoupsRecus == avant; pas++)
            {
                Assert.That(pas, Is.LessThan(PAS_MAX), "le coup n'a pas touché le mannequin");
                controle.Avancer(Pas);
            }
            for (int pas = 0; pas < PAS_MAX && controle.Automate.Etat != EtatDuHeros.Libre; pas++) controle.Avancer(Pas);
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre));
            return coup;
        }

        // Les dégâts d'un coup tels que le mannequin les reçoit : ceux du coup, plus le bonus du temps s'il est sur le temps.
        float DegatsDe(AttaqueDuHeros coup, bool surLeTemps) => surLeTemps ? coup.degats * (1 + temps.bonusDeDegats) : coup.degats;

        // Avec les réglages livrés : le nom, puis le premier coup, 15 hors du temps, puis le deuxième, qui l'enchaîne, 15 × 1,5
        // = 22,5 sur le temps. Au premier coup le nom se tait et reste tu ; chaque coup est retenu avec ce qu'il a valu et
        // son jugement, et son chiffre dit 15 puis 22 (arrondi au pair comme `Mathf.RoundToInt`).
        [Test]
        public void LeNomSeTaitAuPremierCoupEtChaqueCoupEstRetenu()
        {
            mannequin.Fabriquer();
            Assert.That(mannequin.Ecrit, Is.EqualTo(Mannequin.NOM), "le mannequin ne porte pas son nom avant le premier coup");
            Assert.That(mannequin.Texte.text, Is.EqualTo(Mannequin.NOM));
            Assert.That(mannequin.Toile.enabled, Is.True, "le nom écrit n'est pas montré");
            Assert.That(mannequin.DernierSurLeTemps, Is.Null);

            PoserLHorloge(DemiTempsMs);
            var premier = FrapperPuisRecuperer();
            Assert.That(premier.rang, Is.EqualTo(0));
            Assert.That(mannequin.Ecrit, Is.Empty, "le mannequin touché écrit encore");
            Assert.That(mannequin.Toile.enabled, Is.False, "la toile du nom reste allumée après le premier coup");
            Assert.That(mannequin.DerniersDegats, Is.EqualTo(premier.degats));
            Assert.That(mannequin.DernierSurLeTemps, Is.False, "le coup hors du temps n'est pas jugé hors du temps");
            Assert.That(ChiffresDesDegatsTests.Dernier(controle).texte, Is.EqualTo("15"));
            float premiers = mannequin.DerniersDegats;

            PoserLHorloge(0);
            var deuxieme = FrapperPuisRecuperer();
            Assert.That(deuxieme.rang, Is.EqualTo(1), "l'attaque pressée aussitôt libre n'enchaîne pas le deuxième coup");
            Assert.That(mannequin.Ecrit, Is.Empty, "le mannequin écrit au deuxième coup");
            Assert.That(mannequin.CoupsRecus, Is.EqualTo(2));
            Assert.That(mannequin.DerniersDegats, Is.EqualTo(DegatsDe(deuxieme, true)).Within(1e-4));
            Assert.That(mannequin.DernierSurLeTemps, Is.True, "le coup sur le temps n'est pas jugé sur le temps");
            Assert.That(mannequin.DerniersDegats, Is.GreaterThan(premiers), "le coup sur le temps ne vaut pas plus que le coup hors du temps");
            Assert.That(ChiffresDesDegatsTests.Dernier(controle).texte, Is.EqualTo("22"));
        }

        // ------------------------------- le jugement du coup et la jauge de l'ultime lisent le même jugement

        const int INSTANTS_D_UN_TEMPS = 20;

        // Les fautes d'un échantillon de coups : il doit en avoir de chaque sorte, sinon la preuve ne porte sur rien.
        static List<string> FautesDeLEchantillon(int surLeTemps, int horsDuTemps)
        {
            var fautes = new List<string>();
            if (surLeTemps <= 0) fautes.Add("aucun coup « sur le temps » : la charge de l'ultime n'est pas éprouvée");
            if (horsDuTemps <= 0) fautes.Add("aucun coup « hors du temps » : l'absence de charge n'est pas éprouvée");
            return fautes;
        }

        // Vingt vraies attaques d'un vrai héros, pressées à vingt instants répartis sur un temps (de l'instant du temps
        // jusqu'au suivant, d'un vingtième de temps chacun), qui enchaînent les coups de la suite : le mannequin retient
        // chaque coup « sur le temps » aux dégâts du coup parti plus le bonus si la pression tombe dans la demi-fenêtre du
        // joueur autour du battement le plus proche, « hors du temps » aux dégâts du coup sinon, et son chiffre les écrit ; la
        // charge de l'ultime monte d'un cran exactement pour un coup « sur le temps ».
        // L'attendu se tire de la fenêtre et du tempo des réglages, instant par instant.
        [Test]
        public void VingtCoupsRepartisSurUnTempsLeJugementEtLaChargeDeLUltimeDisentLaMemeChose()
        {
            Assert.That(horloge.Preferences.DecalageMs, Is.EqualTo(0), "le décalage des réglages livrés n'est pas nul : la preuve compte à partir du battement");
            double demiFenetre = horloge.Preferences.DemiFenetreMs;
            int surLeTemps = 0, horsDuTemps = 0;
            var rangs = new HashSet<int>();
            for (int k = 0; k < INSTANTS_D_UN_TEMPS; k++)
            {
                double decalageMs = k * DureeDUnTemps * 1000 / INSTANTS_D_UN_TEMPS;
                double ecartAuBattementMs = Math.Min(decalageMs, DureeDUnTemps * 1000 - decalageMs);
                bool attenduSurLeTemps = ecartAuBattementMs <= demiFenetre;
                int chargeAvant = controle.Automate.ChargeDeLUltime;
                int coupsAvant = mannequin.CoupsRecus;

                PoserLHorloge(decalageMs);
                var coup = FrapperPuisRecuperer();
                rangs.Add(coup.rang);

                string instant = "à " + decalageMs.ToString("0.#") + " ms du temps, " + ecartAuBattementMs.ToString("0.#") + " ms du battement le plus proche, coup " + (coup.rang + 1);
                float degats = DegatsDe(coup, attenduSurLeTemps);
                Assert.That(mannequin.CoupsRecus, Is.EqualTo(coupsAvant + 1), instant + " : le coup ne touche pas une fois");
                Assert.That(mannequin.DernierSurLeTemps, Is.EqualTo(attenduSurLeTemps), instant + " : le jugement du coup n'est pas celui de la fenêtre");
                Assert.That(mannequin.DerniersDegats, Is.EqualTo(degats).Within(1e-4), instant);
                Assert.That(ChiffresDesDegatsTests.Dernier(controle).texte, Is.EqualTo(Mathf.RoundToInt(degats).ToString()), instant + " : le chiffre n'écrit pas les dégâts reçus");
                Assert.That(controle.Automate.ChargeDeLUltime - chargeAvant, Is.EqualTo(attenduSurLeTemps ? reglages.chargeParGesteJuste : 0),
                    instant + " : la jauge de l'ultime ne lit pas le jugement du coup");
                if (attenduSurLeTemps) surLeTemps++;
                else horsDuTemps++;
            }

            Assert.That(FautesDeLEchantillon(surLeTemps, horsDuTemps), Is.Empty, "tous les coups sont jugés de même");
            Assert.That(rangs, Has.Count.EqualTo(reglages.suiteDeLAttaque.Length), "les vingt coups ne passent pas par chaque coup de la suite");
            Assert.That(surLeTemps, Is.EqualTo(7), "coups « sur le temps »");
            Assert.That(horsDuTemps, Is.EqualTo(13), "coups « hors du temps »");
            Assert.That(Mathf.RoundToInt(DegatsSurLeTemps), Is.EqualTo(22));
            Assert.That(Mathf.RoundToInt(reglages.suiteDeLAttaque[0].degats), Is.EqualTo(15));
            Assert.That(controle.Automate.ChargeDeLUltime, Is.EqualTo(surLeTemps * reglages.chargeParGesteJuste), "la charge de l'ultime n'a pas gagné un cran par coup « sur le temps »");
            Assert.That(controle.Automate.ChargeDeLUltime, Is.LessThan(reglages.chargeMaximaleDeLUltime), "la jauge est pleine : le plafond cache des crans");
        }

        // Un échantillon qui n'a qu'une sorte de coup, ou aucun, est une faute.
        [Test]
        public void UnEchantillonDeCoupsAUneSeuleSorteEstUneFaute()
        {
            Assert.That(FautesDeLEchantillon(0, 20), Has.Count.EqualTo(1), "vingt coups hors du temps passent");
            Assert.That(FautesDeLEchantillon(20, 0), Has.Count.EqualTo(1), "vingt coups sur le temps passent");
            Assert.That(FautesDeLEchantillon(0, 0), Has.Count.EqualTo(2), "un échantillon sans coup passe");
            Assert.That(FautesDeLEchantillon(7, 13), Is.Empty);
        }

        [Test]
        public void SansMorceauLeCoupNEstNiSurLeTempsNiHorsDuTemps()
        {
            controle.horloge = null;

            FrapperPuisRecuperer();
            Assert.That(mannequin.DerniersDegats, Is.EqualTo(reglages.suiteDeLAttaque[0].degats));
            Assert.That(mannequin.DernierSurLeTemps, Is.Null, "un coup que nul morceau n'a jugé est jugé");
            Assert.That(ChiffresDesDegatsTests.Dernier(controle).texte, Is.EqualTo("15"), "sans morceau, le coup n'écrit pas son chiffre");
        }

        // Le nom à zéro coup, rien au-delà : plus aucune trace du dernier coup.
        [Test]
        public void LeNomSEcritAZeroCoupEtRienAuDela()
        {
            Assert.That(Mannequin.Nom(0), Is.EqualTo(Mannequin.NOM));
            Assert.That(Mannequin.Nom(1), Is.Empty);
            Assert.That(Mannequin.Nom(88), Is.Empty);
        }

        [Test]
        public void LaToileEstFabriqueUneSeuleFoisSousLaPauseSansEntree()
        {
            Assert.That(mannequin.Toile, Is.Null, "la toile existe avant la fabrication");
            Assert.That(mannequin.Texte, Is.Null);

            // Hors du jeu, le démarrage du mannequin ne pose aucune toile dans la scène.
            var demarrer = typeof(Mannequin).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(demarrer, Is.Not.Null, "Mannequin n'a plus de Start");
            demarrer.Invoke(mannequin, null);
            Assert.That(mannequin.Toile, Is.Null, "le mannequin fabrique sa toile dans la scène en édition");

            mannequin.Fabriquer();
            var toile = mannequin.Toile;
            Assert.That(toile, Is.Not.Null, "la fabrication ne pose aucune toile");
            mannequin.Encaisser(reglages, DEGATS_D_ESSAI);
            Assert.That(mannequin.Toile, Is.SameAs(toile), "le premier coup fabrique une autre toile");
            mannequin.Encaisser(reglages, DEGATS_D_ESSAI);
            Assert.That(mannequin.Toile, Is.SameAs(toile), "un deuxième coup fabrique une autre toile");
            // La toile n'est pas sous le mannequin (elle hériterait de son échelle sur une photo) : une seule, dans sa scène.
            Assert.That(mannequin.GetComponentsInChildren<Canvas>(true), Is.Empty, "la toile est sous le mannequin");
            Assert.That(toile.transform.parent, Is.Null, "la toile est sous un autre objet");
            Assert.That(toile.gameObject.scene, Is.EqualTo(mannequin.gameObject.scene), "la toile n'est pas dans la scène du mannequin");

            Assert.That(toile.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
            Assert.That(toile.sortingOrder, Is.LessThan(0), "la toile passe par-dessus la pause");
            Assert.That(toile.GetComponent<GraphicRaycaster>(), Is.Null, "la toile reçoit des entrées");
            var graphiques = toile.GetComponentsInChildren<Graphic>(true);
            Assert.That(graphiques, Is.Not.Empty, "aucun graphique : la preuve ne porte sur rien");
            foreach (var graphique in graphiques)
                Assert.That(graphique.raycastTarget, Is.False, graphique.name + " reçoit des entrées");

            Assert.That(mannequin.Texte.fontSize, Is.EqualTo(reglages.tailleDuTexteDuMannequin));
            Assert.That(mannequin.Texte.color, Is.EqualTo(reglages.couleurDuTexteDuPanneau));
        }

        [Test]
        public void LaRelanceRemetLesCompteursAZeroEtRemetLeNom()
        {
            var relance = Poser(new GameObject("Relance d'essai")).AddComponent<Relance>();
            mannequin.Brancher();

            mannequin.Encaisser(reglages, DEGATS_D_ESSAI, true);
            mannequin.Encaisser(reglages, DEGATS_D_ESSAI, true);
            Assert.That(mannequin.CoupsRecus, Is.EqualTo(2));
            Assert.That(mannequin.DernierSurLeTemps, Is.True);
            relance.Relancer();

            Assert.That(mannequin.CoupsRecus, Is.EqualTo(0));
            Assert.That(mannequin.DegatsRecus, Is.EqualTo(0));
            Assert.That(mannequin.DerniersDegats, Is.EqualTo(0));
            Assert.That(mannequin.Eclaire, Is.False);
            Assert.That(mannequin.DernierSurLeTemps, Is.Null, "le jugement du dernier coup survit à la relance");
            Assert.That(mannequin.Ecrit, Is.EqualTo(Mannequin.NOM), "le mannequin ne reprend pas son nom après la relance");
            Assert.That(mannequin.Texte.text, Is.EqualTo(Mannequin.NOM));
            Assert.That(mannequin.Toile.enabled, Is.True, "le nom n'est pas montré après la relance");

            mannequin.Encaisser(reglages, DEGATS_D_ESSAI);
            Assert.That(mannequin.Ecrit, Is.Empty, "le nom reste écrit après le premier coup qui suit la relance");
            Assert.That(mannequin.Toile.enabled, Is.False);
        }

        // Sans réglages posés, le mannequin n'écrit rien : ni à la fabrication, ni au premier coup, qu'il compte pourtant.
        [Test]
        public void SansReglagesPosesLeMannequinNEcritRienEtCompteSesCoups()
        {
            var corps = Poser(GameObject.CreatePrimitive(PrimitiveType.Cylinder));
            corps.name = "Mannequin sans réglages";
            var sansReglages = corps.AddComponent<Mannequin>();
            Assert.That(sansReglages.reglages, Is.Null);

            Assert.DoesNotThrow(() => sansReglages.Fabriquer(), "fabriquer sans réglages lève");
            Assert.That(sansReglages.Toile, Is.Null, "une toile est fabriquée sans réglages");
            Assert.That(sansReglages.Texte, Is.Null);

            Assert.DoesNotThrow(() => sansReglages.Encaisser(reglages, DEGATS_D_ESSAI));
            Assert.That(sansReglages.Toile, Is.Null, "le premier coup fabrique une toile");
            Assert.That(sansReglages.CoupsRecus, Is.EqualTo(1));
            Assert.That(sansReglages.DerniersDegats, Is.EqualTo(DEGATS_D_ESSAI));
            Assert.That(sansReglages.Ecrit, Is.Empty);
        }

        [Test]
        public void SansCameraPrincipaleFrapperEtPlacerNeLevePas()
        {
            EteindreLesCamerasPrincipales();
            var placer = typeof(Mannequin).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(placer, Is.Not.Null, "Mannequin n'a plus de LateUpdate");

            Assert.DoesNotThrow(() => placer.Invoke(mannequin, null), "le placement lève avant la fabrication");
            mannequin.Fabriquer();
            Assert.DoesNotThrow(() => mannequin.Encaisser(reglages, DEGATS_D_ESSAI));
            var place = mannequin.Texte.rectTransform.anchoredPosition;
            Assert.DoesNotThrow(() => placer.Invoke(mannequin, null), "le placement lève sans caméra");
            Assert.That(mannequin.Texte.rectTransform.anchoredPosition, Is.EqualTo(place), "le texte bouge sans caméra");
        }

        // Rien ne gêne le texte : il se pose au point projeté à `hauteurDuTexteDuMannequin` au-dessus du mannequin, sur un
        // écran de la taille qu'on lui donne.
        [Test]
        public void AvecUneCameraLeTexteSePoseAuDessusDuMannequin()
        {
            EteindreLesCamerasPrincipales();
            var vue = Poser(new GameObject("Caméra d'essai", typeof(Camera))).GetComponent<Camera>();
            vue.tag = "MainCamera";
            vue.transform.position = mannequin.transform.position + Vector3.up * reglages.hauteurDuTexteDuMannequin + Vector3.back * 10;
            vue.transform.LookAt(mannequin.transform.position + Vector3.up * reglages.hauteurDuTexteDuMannequin);
            mannequin.HerosDeLaScene = controle;

            mannequin.Fabriquer();
            mannequin.Placer(vue, ECRAN_LARGEUR, ECRAN_HAUTEUR);
            var attendu = PanneauDesCommandes.PointALEcran(vue, ECRAN_LARGEUR, ECRAN_HAUTEUR, mannequin.transform.position + Vector3.up * reglages.hauteurDuTexteDuMannequin);
            var pose = mannequin.Texte.rectTransform.anchoredPosition;
            Assert.That(pose.x, Is.EqualTo(attendu.x).Within(1e-3), "le texte libre n'est pas au point");
            Assert.That(pose.y, Is.EqualTo(attendu.y).Within(1e-3));
            Assert.That(mannequin.TexteLibre, Is.True);
        }

        // ------------------------------- la place du texte, hors de l'interface

        const int ECRAN_LARGEUR = 1600, ECRAN_HAUTEUR = 900;
        const float TOLERANCE_PX = 0.5f;
        static readonly Vector3 LOIN = new Vector3(600, 0, -600);
        static readonly (int largeur, int hauteur)[] RESOLUTIONS = { (1280, 720), (1600, 900), (1920, 1080), (1280, 800) };
        // Une image de la marche : à trente par seconde, 0,23 m à la vitesse de marche livrée.
        const float PAS_DE_MARCHE_S = 1f / 30f;
        const int PAS_DE_MARCHE_MAX = 400;
        // Le héros est arrivé au cercle à moins d'un pas ; une marche contre un mur n'avance plus de plus que ça.
        const float ARRIVEE_M = 0.25f;
        const float BLOQUE_M = 1e-3f;
        // Le temps du morceau où le héros, dans le cercle, lance la salle.
        const double TEMPS_DU_LANCEMENT = 8.5;
        // La part de l'arène où le héros peut se tenir, depuis son milieu ; le pas de la recherche ; sa distance minimale au
        // mannequin.
        const float ARENE_UTILE_M = 8f;
        const float PAS_DE_LA_RECHERCHE_M = 0.5f;
        const float DISTANCE_AU_MANNEQUIN_M = 1.5f;

        ReglagesDeLaSalle reglagesDeLaSalle;
        SalleLivreeEnEssai essai;
        PanneauDesCommandes panneau;

        // La salle livrée loin de l'arène, ses bords, un vrai panneau des commandes sur le héros de l'essai, et le
        // mannequin copié de la scène, qui lit ce héros et ce panneau.
        void PoserLEssai()
        {
            reglagesDeLaSalle = Object.Instantiate(PremierCoupTests.ReglagesLivres());
            essai = new SalleLivreeEnEssai(PremierCoupTests.TexteLivre(), reglagesDeLaSalle, LOIN);
            essai.PoserLesBords();
            panneau = Poser(new GameObject("Panneau d'essai")).AddComponent<PanneauDesCommandes>();
            panneau.heros = essai.Heros;
            panneau.salle = essai.Salle;
            panneau.NomDeLaTouche = touche => touche.ToUpperInvariant();
            panneau.Fabriquer();
            Assert.That(panneau.Toile, Is.Not.Null, "le panneau n'est pas fabriqué : son rectangle ne prouve rien");
            Assert.That(panneau.Visible, Is.True, "la salle attend : le panneau devrait se montrer entier");
            essai.Mannequin.HerosDeLaScene = essai.Heros;
            essai.Mannequin.PanneauDeLaScene = panneau;
        }

        // Le héros entre dans le cercle et lance la salle : le panneau se replie, son seul rappel reste.
        void ReplierLePanneau()
        {
            essai.PlacerLeHerosDansLeCercle();
            essai.Image(TEMPS_DU_LANCEMENT);
            Assert.That(essai.Salle.EnCombat, Is.True, "le héros dans le cercle ne lance pas la salle");
            panneau.Actualiser();
            Assert.That(panneau.Visible, Is.False, "la salle en combat, le panneau reste entier");
            Assert.That(panneau.RappelVisible, Is.True, "la salle en combat, le rappel ne se voit pas");
        }

        // Les rectangles de l'interface de l'essai sur un écran de `largeur` × `hauteur`, tirés ici de la fonction de
        // chaque écran : les deux jauges, la rangée du combo, le bandeau et le rappel de la pause, plus le panneau entier
        // quand il est affiché. La preuve ne relit pas la liste que le mannequin se donne.
        List<Rect> Interface(int largeur, int hauteur)
        {
            var liste = InterfaceSansLePanneau(largeur, hauteur);
            if (panneau.Visible) liste.Add(PanneauDesCommandes.Rectangle(essai.Heros.reglages, panneau.Rangees));
            foreach (var rectangle in liste)
                Assert.That(rectangle.width > 0 && rectangle.height > 0, Is.True, "un rectangle de l'interface est vide : " + rectangle);
            return liste;
        }

        // Ce que le panneau, entier ou replié, laisse toujours à l'écran : tout sauf le panneau entier.
        List<Rect> InterfaceSansLePanneau(int largeur, int hauteur)
        {
            var heros = essai.Heros.reglages;
            var couches = essai.Horloge.couches;
            Assert.That(couches, Is.Not.Null, "le morceau de l'essai n'a pas de couches : la rangée du combo manquerait à l'interface");
            return new List<Rect>
            {
                JaugeDeVie.Rectangle(heros, hauteur),
                JaugeDeLUltime.Rectangle(heros, hauteur),
                CompteurDuCombo.RectangleDeLaRangee(heros, couches, hauteur),
                BandeauDeLArene.Rectangle(heros, largeur, hauteur),
                PanneauDesCommandes.RectangleDuRappel(heros),
            };
        }

        // Où le héros se tient pour que le texte, posé au point du monde sans plus, tombe sous le panneau entier et sous
        // lui seul : parmi les places de l'arène, celle qui l'y enfonce le plus, dans l'écran et hors de tout autre
        // rectangle de l'interface. Nul s'il n'y en a aucune : la preuve qui s'en sert doit alors échouer.
        Vector3? PlaceSousLePanneauSeul(int largeur, int hauteur)
        {
            var m = essai.Mannequin;
            m.Placer(essai.Camera, largeur, hauteur);
            var taille = m.RectangleDuTexte.Value.size;
            var point = m.transform.position + Vector3.up * m.reglages.hauteurDuTexteDuMannequin;
            var entier = panneau.RectangleALEcran;
            var autres = InterfaceSansLePanneau(largeur, hauteur);
            var ecran = new Rect(0, 0, largeur, hauteur);
            Vector3? meilleure = null;
            float enfoncement = TOLERANCE_PX;
            float y = essai.Heros.transform.position.y;
            for (float x = -ARENE_UTILE_M; x <= ARENE_UTILE_M; x += PAS_DE_LA_RECHERCHE_M)
            {
                for (float z = -ARENE_UTILE_M; z <= ARENE_UTILE_M; z += PAS_DE_LA_RECHERCHE_M)
                {
                    var place = new Vector3(LOIN.x + x, y, LOIN.z + z);
                    if (Vector2.Distance(new Vector2(place.x, place.z), new Vector2(m.transform.position.x, m.transform.position.z)) < DISTANCE_AU_MANNEQUIN_M) continue;
                    essai.Heros.Placer(place);
                    essai.Suivre();
                    Vector2 centre;
                    try { centre = PanneauDesCommandes.PointALEcran(essai.Camera, largeur, hauteur, point); }
                    catch (InvalidOperationException) { continue; }
                    var ancienne = new Rect(centre - taille / 2, taille);
                    if (ancienne.xMin < 0 || ancienne.yMin < 0 || ancienne.xMax > ecran.xMax || ancienne.yMax > ecran.yMax) continue;
                    if (autres.Any(r => Coupe(ancienne, r))) continue;
                    float dessous = Mathf.Min(Mathf.Min(ancienne.xMax, entier.xMax) - Mathf.Max(ancienne.xMin, entier.xMin),
                        Mathf.Min(ancienne.yMax, entier.yMax) - Mathf.Max(ancienne.yMin, entier.yMin));
                    if (dessous > enfoncement)
                    {
                        enfoncement = dessous;
                        meilleure = place;
                    }
                }
            }
            return meilleure;
        }

        // Vrai si `r` coupe `autre` de plus que la tolérance : se toucher n'est pas se couper.
        static bool Coupe(Rect r, Rect autre) =>
            Mathf.Min(r.xMax, autre.xMax) - Mathf.Max(r.xMin, autre.xMin) > TOLERANCE_PX
            && Mathf.Min(r.yMax, autre.yMax) - Mathf.Max(r.yMin, autre.yMin) > TOLERANCE_PX;

        // Les fautes d'un rectangle de texte sur un écran de `largeur` × `hauteur` : vide, hors de l'écran, ou coupant un
        // rectangle de l'interface.
        static List<string> FautesDuTexte(string quoi, Rect texte, IReadOnlyList<Rect> interfaceDeLEcran, int largeur, int hauteur)
        {
            var fautes = new List<string>();
            if (!(texte.width > 0 && texte.height > 0)) fautes.Add(quoi + " : le texte est vide, " + texte);
            if (texte.xMin < -TOLERANCE_PX || texte.yMin < -TOLERANCE_PX || texte.xMax > largeur + TOLERANCE_PX || texte.yMax > hauteur + TOLERANCE_PX)
                fautes.Add(quoi + " : le texte sort de l'écran " + largeur + " × " + hauteur + " : " + texte);
            foreach (var rectangle in interfaceDeLEcran)
                if (Coupe(texte, rectangle)) fautes.Add(quoi + " : le texte " + texte + " coupe " + rectangle);
            return fautes;
        }

        // Le héros marche d'un pas à la fois, la caméra le suit ; `sens` dit où il va (nul : il s'arrête), `chaquePas` est
        // joué après chaque pas. La marche s'arrête aussi quand le héros n'avance plus : un mur.
        void Marcher(Func<Vector2> sens, Action chaquePas)
        {
            int pas = 0;
            while (true)
            {
                var vers = sens();
                if (vers == Vector2.zero) break;
                Assert.That(++pas, Is.LessThan(PAS_DE_MARCHE_MAX), "le héros n'arrive pas : la marche ne finit pas");
                var avant = essai.Heros.transform.position;
                essai.Heros.Automate.Diriger(vers);
                essai.Heros.Avancer(PAS_DE_MARCHE_S);
                Physics.SyncTransforms();
                essai.Suivre();
                chaquePas();
                if (Vector3.Distance(avant, essai.Heros.transform.position) < BLOQUE_M) break;
            }
            essai.Heros.Automate.Diriger(Vector2.zero);
        }

        // La marche du joueur qui relance : de sa place de départ au cercle, puis tout droit jusqu'au bord sud, puis le long
        // de ce bord jusqu'au mur ouest, puis jusqu'au mur est. Rend le nombre de pas joués.
        int MarcherJusquAuBordSud(Action chaquePas)
        {
            int pas = 0;
            Action compter = () => { pas++; chaquePas(); };
            essai.PlacerLeHerosAuDepart();
            var cercle = essai.Salle.depart.position;
            Marcher(() =>
            {
                var ecart = cercle - essai.Heros.transform.position;
                var plan = new Vector2(ecart.x, ecart.z);
                return plan.magnitude < ARRIVEE_M ? Vector2.zero : plan.normalized;
            }, compter);
            Marcher(() => Vector2.down, compter);
            Marcher(() => Vector2.left, compter);
            Marcher(() => Vector2.right, compter);
            return pas;
        }

        // Écrit le nom : le mannequin est remis à zéro coup.
        void EcrireLeNom()
        {
            essai.Mannequin.Remettre();
            Assert.That(essai.Mannequin.Ecrit, Is.EqualTo(Mannequin.NOM));
        }

        // Le nom écrit, sur la marche, à une résolution : les fautes de sa place, et le nombre de pas où l'ancienne pose,
        // au point du monde sans plus, aurait coupé l'interface ou serait sortie de l'écran.
        (List<string> fautes, int anciennePoseFautive, int pas) ParcourirLaMarche(int largeur, int hauteur)
        {
            EcrireLeNom();
            var mannequin = essai.Mannequin;
            var fautes = new List<string>();
            int anciennePoseFautive = 0;
            int pas = MarcherJusquAuBordSud(() =>
            {
                string quoi = "le nom à " + largeur + " × " + hauteur + ", le héros en " + essai.Heros.transform.position;
                // Un point derrière la caméra lève ici : la marche doit toujours le voir.
                var point = mannequin.transform.position + Vector3.up * mannequin.reglages.hauteurDuTexteDuMannequin;
                var ecran = PanneauDesCommandes.PointALEcran(essai.Camera, largeur, hauteur, point);
                mannequin.Placer(essai.Camera, largeur, hauteur);
                var texte = mannequin.RectangleDuTexte.Value;
                var interfaceDeLEcran = Interface(largeur, hauteur);
                fautes.AddRange(FautesDuTexte(quoi, texte, interfaceDeLEcran, largeur, hauteur));
                var ancienne = new Rect(ecran - texte.size / 2, texte.size);
                if (FautesDuTexte(quoi, ancienne, interfaceDeLEcran, largeur, hauteur).Count > 0) anciennePoseFautive++;
            });
            return (fautes, anciennePoseFautive, pas);
        }

        // Le héros marche de sa place de départ au cercle puis le long du bord sud ; à chaque pas le rectangle du nom reste
        // dans l'écran et ne coupe aucun rectangle de l'interface : le panneau entier quand il est affiché, son seul rappel
        // quand il est replié.
        void VerifierLaMarche(bool panneauReplie)
        {
            PoserLEssai();
            if (panneauReplie) ReplierLePanneau();
            foreach (var (largeur, hauteur) in RESOLUTIONS)
            {
                var (fautes, _, pas) = ParcourirLaMarche(largeur, hauteur);
                Assert.That(pas, Is.GreaterThan(3 * 16), "la marche est trop courte pour prouver le placement");
                Assert.That(fautes, Is.Empty, string.Join("\n", fautes.Take(8)));
            }
        }

        [Test]
        public void LeTexteDuMannequinResteEntierEtHorsDeLInterfaceLeLongDeLaMarche()
        {
            VerifierLaMarche(panneauReplie: false);
        }

        [Test]
        public void LeTexteDuMannequinResteEntierEtHorsDeLInterfaceLeLongDeLaMarchePanneauReplie()
        {
            VerifierLaMarche(panneauReplie: true);
        }

        // La marche montre le défaut : sans la correction, au point du monde, le nom passe sous l'interface (ou sort de
        // l'écran) à un pas au moins ; sinon la marche ne prouve rien. Le cas du panneau entier est prouvé à part, par la
        // recherche d'une place (`LeTexteEviteLePanneauAffiche`).
        [Test]
        public void SansLaCorrectionLeTexteAuPointDuMondePasseSousLInterfaceEnMarchant()
        {
            PoserLEssai();
            int fautifs = 0;
            foreach (var (largeur, hauteur) in RESOLUTIONS)
            {
                var (_, anciennePoseFautive, pas) = ParcourirLaMarche(largeur, hauteur);
                TestContext.WriteLine("nom à " + largeur + " × " + hauteur + " : " + anciennePoseFautive + " pas fautifs sur " + pas);
                fautifs += anciennePoseFautive;
            }
            Assert.That(fautifs, Is.GreaterThan(0), "le nom : l'ancien placement ne coupe jamais l'interface sur la marche : elle ne prouve rien");
        }

        // Salle en combat, panneau replié : le texte se pose à son point du monde, même là où le panneau entier se trouvait,
        // puisque seul le rappel se montre. Rouge avec un mannequin qui évite aussi le panneau caché.
        [TestCase(1280, 720)]
        [TestCase(1600, 900)]
        [TestCase(1920, 1080)]
        [TestCase(1280, 800)]
        public void LeNomResteAuPointDuMondeQuandLePanneauEstReplie(int largeur, int hauteur)
        {
            PoserLEssai();
            EcrireLeNom();
            ReplierLePanneau();
            var place = PlaceSousLePanneauSeul(largeur, hauteur);
            Assert.That(place.HasValue, Is.True, "à " + largeur + " × " + hauteur + ", aucune place du héros ne met le nom au point du monde sous le panneau entier : la preuve ne prouve rien");
            essai.Heros.Placer(place.Value);
            essai.Suivre();
            var m = essai.Mannequin;
            m.Placer(essai.Camera, largeur, hauteur);

            var point = PanneauDesCommandes.PointALEcran(essai.Camera, largeur, hauteur, m.transform.position + Vector3.up * m.reglages.hauteurDuTexteDuMannequin);
            var texte = m.RectangleDuTexte.Value;
            Assert.That(Coupe(texte, panneau.RectangleALEcran), Is.True, "le texte n'est pas là où le panneau entier se trouvait : la preuve ne prouve rien");
            Assert.That(texte.center.x, Is.EqualTo(point.x).Within(1e-3), "le texte n'est pas à son point du monde, le panneau étant replié");
            Assert.That(texte.center.y, Is.EqualTo(point.y).Within(1e-3), "le texte n'est pas à son point du monde, le panneau étant replié");
            Assert.That(m.TexteLibre, Is.True);
            var fautes = FautesDuTexte("le nom", texte, Interface(largeur, hauteur), largeur, hauteur);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
        }

        // Panneau affiché (la salle attend) : le texte, à la même place du héros, l'évite toujours et quitte son point du monde.
        [TestCase(1280, 720)]
        [TestCase(1600, 900)]
        [TestCase(1920, 1080)]
        [TestCase(1280, 800)]
        public void LeTexteEviteLePanneauAffiche(int largeur, int hauteur)
        {
            PoserLEssai();
            EcrireLeNom();
            var place = PlaceSousLePanneauSeul(largeur, hauteur);
            Assert.That(place.HasValue, Is.True, "à " + largeur + " × " + hauteur + ", aucune place du héros ne met le nom au point du monde sous le panneau entier : la preuve ne prouve rien");
            essai.Heros.Placer(place.Value);
            essai.Suivre();
            var m = essai.Mannequin;
            m.Placer(essai.Camera, largeur, hauteur);

            var point = PanneauDesCommandes.PointALEcran(essai.Camera, largeur, hauteur, m.transform.position + Vector3.up * m.reglages.hauteurDuTexteDuMannequin);
            var texte = m.RectangleDuTexte.Value;
            Assert.That(panneau.Visible, Is.True);
            Assert.That(Coupe(texte, panneau.RectangleALEcran), Is.False, "le texte coupe le panneau affiché : " + texte + " et " + panneau.RectangleALEcran);
            Assert.That(Vector2.Distance(texte.center, point), Is.GreaterThan(TOLERANCE_PX), "le texte est resté au point du monde, sous le panneau");
            Assert.That(m.TexteLibre, Is.True);
            var fautes = FautesDuTexte("le nom", texte, Interface(largeur, hauteur), largeur, hauteur);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
        }

        // Le contrôle voit la faute : un texte posé sous le panneau, un texte hors de l'écran, un texte vide.
        [Test]
        public void UnTextePoseSousLePanneauOuHorsDeLEcranEstVuFautif()
        {
            PoserLEssai();
            var (largeur, hauteur) = (ECRAN_LARGEUR, ECRAN_HAUTEUR);
            var interfaceDeLEcran = Interface(largeur, hauteur);
            var sousLePanneau = interfaceDeLEcran[interfaceDeLEcran.Count - 1];
            var taille = new Vector2(sousLePanneau.width / 2, sousLePanneau.height / 4);
            Assert.That(FautesDuTexte("sous le panneau", new Rect(sousLePanneau.center - taille / 2, taille), interfaceDeLEcran, largeur, hauteur), Is.Not.Empty);
            Assert.That(FautesDuTexte("hors de l'écran", new Rect(largeur - 10, 10, 100, 20), interfaceDeLEcran, largeur, hauteur), Is.Not.Empty);
            Assert.That(FautesDuTexte("vide", new Rect(largeur / 2f, hauteur / 2f, 0, 0), interfaceDeLEcran, largeur, hauteur), Is.Not.Empty);
            Assert.That(FautesDuTexte("libre", new Rect(largeur / 2f, hauteur / 2f, 40, 20), interfaceDeLEcran, largeur, hauteur), Is.Empty, "le contrôle voit une faute à un texte libre");
        }

        // La fonction qui place : au point voulu quand rien ne gêne, collée au rectangle sinon, dans l'écran toujours, et
        // elle dit quand rien ne convient.
        [Test]
        public void AuPlusPresPoseLeTexteAuPointOuColleAuRectangleSansLeCouper()
        {
            var taille = new Vector2(200, 40);
            var aucun = new List<Rect>();
            var libre = Mannequin.AuPlusPres(new Vector2(500, 400), taille, 1000, 800, aucun, out bool estLibre);
            Assert.That(estLibre, Is.True);
            Assert.That(libre.center, Is.EqualTo(new Vector2(500, 400)));

            var bloc = new Rect(450, 380, 100, 40);
            var autour = Mannequin.AuPlusPres(new Vector2(500, 400), taille, 1000, 800, new[] { bloc }, out estLibre);
            Assert.That(estLibre, Is.True);
            Assert.That(Coupe(autour, bloc), Is.False, "le texte coupe le rectangle : " + autour);
            Assert.That(Vector2.Distance(autour.center, new Vector2(500, 400)), Is.GreaterThan(0), "le texte n'a pas bougé de sous le rectangle");
            // Le plus proche : le haut ou le bas du rectangle, à moitié du texte de lui.
            Assert.That(Vector2.Distance(autour.center, new Vector2(500, 400)), Is.EqualTo(Mathf.Min(bloc.yMax + taille.y / 2 - 400, 400 - (bloc.yMin - taille.y / 2))).Within(1e-3));

            var horsEcran = Mannequin.AuPlusPres(new Vector2(-300, 2000), taille, 1000, 800, aucun, out estLibre);
            Assert.That(estLibre, Is.True);
            Assert.That(horsEcran, Is.EqualTo(new Rect(0, 800 - taille.y, taille.x, taille.y)), "le texte d'un point hors de l'écran n'est pas ramené dans le coin");

            var tout = new Rect(0, 0, 1000, 800);
            var rien = Mannequin.AuPlusPres(new Vector2(500, 400), taille, 1000, 800, new[] { tout }, out estLibre);
            Assert.That(estLibre, Is.False, "un écran couvert laisse une place libre");
            Assert.That(rien.xMin >= 0 && rien.xMax <= 1000 && rien.yMin >= 0 && rien.yMax <= 800, Is.True, "à défaut de place, le texte sort de l'écran");
        }
    }
}
