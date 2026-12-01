using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le texte qui reste écrit au-dessus du mannequin : son nom avant le premier coup, puis le compte des coups reçus,
    // ce qu'a valu le dernier et s'il était sur le temps, sa phrase au singulier et au pluriel, la toile fabriquée une
    // fois (jamais en édition), sous la pause et sans entrée, et la relance qui remet les compteurs à zéro et le nom.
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

        float Pas => reglages.dureeDuCoup / PAS_PAR_COUP;
        double DureeDUnTemps => 60.0 / temps.tempo;
        double DemiTempsMs => DureeDUnTemps * 1000 / 2;
        float DegatsSurLeTemps => reglages.degatsDuCoup * (1 + temps.bonusDeDegats);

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
            float distance = (controle.Corps.radius + mannequin.Rayon + reglages.porteeDuCoup + mannequin.Rayon) / 2;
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

        // Le héros attaque, puis avance jusqu'au coup qui touche le mannequin, puis jusqu'à sa récupération.
        void FrapperPuisRecuperer()
        {
            var vers = mannequin.transform.position - controle.transform.position;
            Assert.That(controle.Commander(ActionDuHeros.Attaque, new Vector2(vers.x, vers.z)), Is.True);
            int avant = mannequin.CoupsRecus;
            for (int pas = 0; mannequin.CoupsRecus == avant; pas++)
            {
                Assert.That(pas, Is.LessThan(PAS_MAX), "le coup n'a pas touché le mannequin");
                controle.Avancer(Pas);
            }
            for (int pas = 0; pas < PAS_MAX && controle.Automate.Etat != EtatDuHeros.Libre; pas++) controle.Avancer(Pas);
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre));
        }

        // Avec les réglages livrés : le nom, puis 10 hors du temps, puis 15 sur le temps, donc « 1 coup · dernier : 10,
        // hors du temps » puis « 2 coups · dernier : 15, sur le temps ».
        [Test]
        public void ChaqueCoupLaisseUneTraceEcriteQuiResteEtSeMetAJour()
        {
            mannequin.Fabriquer();
            Assert.That(mannequin.Ecrit, Is.EqualTo(Mannequin.NOM), "le mannequin ne porte pas son nom avant le premier coup");
            Assert.That(mannequin.Texte.text, Is.EqualTo(Mannequin.NOM));
            Assert.That(mannequin.Toile.enabled, Is.True, "le nom écrit n'est pas montré");
            Assert.That(mannequin.DernierSurLeTemps, Is.Null);

            PoserLHorloge(DemiTempsMs);
            FrapperPuisRecuperer();
            Assert.That(mannequin.Ecrit, Is.EqualTo(string.Format(Mannequin.PHRASE_D_UN_COUP, 1, Mathf.RoundToInt(reglages.degatsDuCoup)) + Mannequin.HORS_DU_TEMPS));
            Assert.That(mannequin.Ecrit, Is.EqualTo("1 coup · dernier : 10, hors du temps"));
            Assert.That(mannequin.Texte.text, Is.EqualTo(mannequin.Ecrit));
            Assert.That(mannequin.DernierSurLeTemps, Is.False, "le coup hors du temps n'est pas jugé hors du temps");
            float premiers = mannequin.DerniersDegats;

            PoserLHorloge(0);
            FrapperPuisRecuperer();
            Assert.That(mannequin.Ecrit, Is.EqualTo(string.Format(Mannequin.PHRASE_DES_COUPS, 2, Mathf.RoundToInt(DegatsSurLeTemps)) + Mannequin.SUR_LE_TEMPS));
            Assert.That(mannequin.Ecrit, Is.EqualTo("2 coups · dernier : 15, sur le temps"));
            Assert.That(mannequin.DernierSurLeTemps, Is.True, "le coup sur le temps n'est pas jugé sur le temps");
            Assert.That(mannequin.DerniersDegats, Is.GreaterThan(premiers), "le coup sur le temps ne vaut pas plus que le coup hors du temps");
            Assert.That(mannequin.Toile.enabled, Is.True, "le texte écrit n'est pas montré");
        }

        [Test]
        public void SansMorceauLaTraceNeDitNiSurLeTempsNiHorsDuTemps()
        {
            controle.horloge = null;

            FrapperPuisRecuperer();
            Assert.That(mannequin.Ecrit, Is.EqualTo(string.Format(Mannequin.PHRASE_D_UN_COUP, 1, 10)));
            Assert.That(mannequin.Ecrit, Does.Not.Contain("temps"));
            Assert.That(mannequin.DernierSurLeTemps, Is.Null, "un coup que nul morceau n'a jugé est jugé");
        }

        [Test]
        public void LaTraceDitLeNomAZeroCoupLeSingulierAUnEtLePlurielAuDela()
        {
            Assert.That(Mannequin.Trace(0, 0, null), Is.EqualTo(Mannequin.NOM));
            Assert.That(Mannequin.Trace(1, 10, null), Is.EqualTo(string.Format(Mannequin.PHRASE_D_UN_COUP, 1, 10)));
            Assert.That(Mannequin.Trace(2, 15, null), Is.EqualTo(string.Format(Mannequin.PHRASE_DES_COUPS, 2, 15)));
            Assert.That(Mannequin.Trace(1, 10, null), Is.Not.EqualTo(Mannequin.Trace(2, 10, null)));

            Assert.That(Mannequin.Trace(1, 10, true), Does.EndWith(Mannequin.SUR_LE_TEMPS));
            Assert.That(Mannequin.Trace(1, 10, false), Does.EndWith(Mannequin.HORS_DU_TEMPS));
            Assert.That(Mannequin.Trace(1, 10, true), Is.Not.EqualTo(Mannequin.Trace(1, 10, null)));
            Assert.That(Mannequin.Trace(1, 10, false), Is.Not.EqualTo(Mannequin.Trace(1, 10, null)));
            Assert.That(Mannequin.Trace(1, 10, true), Is.Not.EqualTo(Mannequin.Trace(1, 10, false)));
        }

        [Test]
        public void LaTraceArrondiLesDegatsALEntier()
        {
            Assert.That(Mannequin.Trace(3, 14.6f, null), Is.EqualTo(string.Format(Mannequin.PHRASE_DES_COUPS, 3, 15)));
            Assert.That(Mannequin.Trace(3, 14.4f, null), Is.EqualTo(string.Format(Mannequin.PHRASE_DES_COUPS, 3, 14)));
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
            Assert.That(mannequin.GetComponentsInChildren<Canvas>(true), Has.Length.EqualTo(1));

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
            Assert.That(mannequin.Ecrit, Is.EqualTo(string.Format(Mannequin.PHRASE_D_UN_COUP, 1, Mathf.RoundToInt(DEGATS_D_ESSAI))));
            Assert.That(mannequin.Toile.enabled, Is.True);
        }

        [Test]
        public void SansReglagesPosesLaToileAttendLePremierCoupEtPrendLeReglageDuCoup()
        {
            var corps = Poser(GameObject.CreatePrimitive(PrimitiveType.Cylinder));
            corps.name = "Mannequin sans réglages";
            var sansReglages = corps.AddComponent<Mannequin>();
            Assert.That(sansReglages.reglages, Is.Null);

            Assert.DoesNotThrow(() => sansReglages.Fabriquer(), "fabriquer sans réglages lève");
            Assert.That(sansReglages.Toile, Is.Null, "une toile est fabriquée sans réglages");
            Assert.That(sansReglages.Texte, Is.Null);

            Assert.DoesNotThrow(() => sansReglages.Encaisser(reglages, DEGATS_D_ESSAI));
            Assert.That(sansReglages.Toile, Is.Not.Null, "le premier coup ne fabrique aucune toile");
            Assert.That(sansReglages.Texte.fontSize, Is.EqualTo(reglages.tailleDuTexteDuMannequin));
            Assert.That(sansReglages.Ecrit, Is.EqualTo(string.Format(Mannequin.PHRASE_D_UN_COUP, 1, Mathf.RoundToInt(DEGATS_D_ESSAI))));
            Assert.That(sansReglages.Texte.text, Is.EqualTo(sansReglages.Ecrit));
            Assert.That(sansReglages.Toile.enabled, Is.True);
        }

        [Test]
        public void SansCameraPrincipaleFrapperEtPlacerNeLevePas()
        {
            EteindreLesCamerasPrincipales();
            var placer = typeof(Mannequin).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(placer, Is.Not.Null, "Mannequin n'a plus de LateUpdate");

            Assert.DoesNotThrow(() => placer.Invoke(mannequin, null), "le placement lève avant le premier coup");
            Assert.DoesNotThrow(() => mannequin.Encaisser(reglages, DEGATS_D_ESSAI));
            var place = mannequin.Texte.rectTransform.anchoredPosition;
            Assert.DoesNotThrow(() => placer.Invoke(mannequin, null), "le placement lève sans caméra");
            Assert.That(mannequin.Texte.rectTransform.anchoredPosition, Is.EqualTo(place), "le texte bouge sans caméra");
        }

        [Test]
        public void AvecUneCameraLeTexteSePoseAuDessusDuMannequin()
        {
            EteindreLesCamerasPrincipales();
            var vue = Poser(new GameObject("Caméra d'essai", typeof(Camera))).GetComponent<Camera>();
            vue.tag = "MainCamera";
            vue.transform.position = mannequin.transform.position + Vector3.up * reglages.hauteurDuTexteDuMannequin + Vector3.back * 10;
            vue.transform.LookAt(mannequin.transform.position + Vector3.up * reglages.hauteurDuTexteDuMannequin);

            mannequin.Encaisser(reglages, DEGATS_D_ESSAI);
            var attendu = vue.WorldToScreenPoint(mannequin.transform.position + Vector3.up * reglages.hauteurDuTexteDuMannequin);
            var pose = mannequin.Texte.rectTransform.anchoredPosition;
            Assert.That(attendu.z, Is.GreaterThan(0));
            Assert.That(pose.x, Is.EqualTo(attendu.x).Within(1e-3));
            Assert.That(pose.y, Is.EqualTo(attendu.y).Within(1e-3));
        }
    }
}
