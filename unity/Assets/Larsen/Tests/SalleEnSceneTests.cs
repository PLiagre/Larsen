using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Une salle jouée en scène, loin de l'arène, sur une horloge audio posée par le test, image par image : un héros, un
    // morceau, le catalogue livré, un cercle de départ, quatre entrées, une porte, et un fichier de salle écrit par le
    // test.
    //   - Tant que le héros n'entre pas dans le cercle, rien n'entre. Entré, la salle s'ouvre sur le temps suivant.
    //   - Chaque vague entre sur le temps que sa donnée dit, jamais avant, au plus une image après ; plus tôt quand il
    //     reste assez peu d'ennemis. Ses ennemis sont ceux de la donnée, à leurs entrées, éveillés.
    //   - Un ennemi tombé ne revient pas. La porte ne s'ouvre pas tant qu'un ennemi vit, ni tant qu'une vague n'est pas
    //     partie ; elle s'ouvre quand le dernier tombe, et la franchir sort de la salle, une fois.
    //   - La pause n'avance pas la salle. Le combo continue d'une vague à l'autre.
    //   - La salle du jeu, celle de la scène, est acceptée par le cœur avec les types du catalogue et ses entrées.
    // Tous les chiffres viennent des réglages livrés.
    public class SalleEnSceneTests
    {
        public const string CHEMIN_DES_REGLAGES = "Assets/Larsen/Salles/ReglagesDeLaSalle.asset";
        public const string CHEMIN_DE_LA_SALLE_DU_JEU = "Assets/Larsen/Salles/SalleDuJeu.txt";
        static readonly Vector3 AILLEURS = new Vector3(600, 0, 600);
        static readonly string[] ENTREES = { "nord-est", "nord-ouest", "sud-est", "sud-ouest" };
        // Le temps du morceau au milieu duquel le héros entre dans le cercle : la salle s'ouvre au temps suivant.
        const int TEMPS_DE_L_ENTREE = 8;
        const int OUVERTURE = TEMPS_DE_L_ENTREE + 1;
        // Les images d'un temps du morceau : une vague entre au plus une image après son temps.
        const int IMAGES_PAR_TEMPS = 16;
        // Trois vagues qui ne partent que par leurs temps : ouverture + 4, puis 8 temps, puis 8 temps.
        const string TROIS_VAGUES = "vague apres 4 : contact@nord-est contact@nord-ouest\nvague apres 8 : tireur@sud-est\nvague apres 8 : lourd@sud-ouest contact\n";
        static readonly long[] TEMPS_DES_TROIS_VAGUES = { OUVERTURE + 4, OUVERTURE + 12, OUVERTURE + 20 };
        // Les mêmes temps, avec des archers, qui restent couchés en tombant.
        const string VAGUES_D_ARCHERS = "vague apres 4 : tireur@nord-est tireur@nord-ouest\nvague apres 8 : tireur@sud-est\n";

        sealed class SourceAudioPosee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => 48000;
        }

        // Une source qui ne joue rien : l'horloge ne se recale pas sur elle.
        sealed class SortieMuette : ISortieDuMorceau
        {
            public long Position => 0;
            public bool Joue => false;
            public void Programmer(AudioClip clip, double depart) { }
            public void Arreter() { }
        }

        public static ReglagesDeLaSalle ReglagesLivres()
        {
            var livre = AssetDatabase.LoadAssetAtPath<ReglagesDeLaSalle>(CHEMIN_DES_REGLAGES);
            Assert.That(livre, Is.Not.Null, "les réglages de la salle ne sont pas à " + CHEMIN_DES_REGLAGES);
            return Object.Instantiate(livre);
        }

        ReglagesDuHeros reglagesDuHeros;
        ReglagesDuTemps temps;
        ReglagesDesCouches couches;
        ReglagesDeLaSalle reglages;
        ControleDuHeros controle;
        HorlogeDuMorceau horloge;
        ComboDuHeros combo;
        ControleDeLaSalle salle;
        Porte porte;
        SourceAudioPosee source;
        int sorties;
        readonly List<Object> aDetruire = new List<Object>();
        readonly List<DepartDeVague> departs = new List<DepartDeVague>();

        double DureeDUnTemps => 60.0 / temps.tempo;

        [SetUp]
        public void Preparer()
        {
            reglagesDuHeros = HerosTests.ReglageLivre();
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            couches = CouchesEnSceneTests.CouchesLivrees();
            reglages = ReglagesLivres();
            aDetruire.AddRange(new Object[] { reglagesDuHeros, temps, couches, reglages });

            controle = Poser(new GameObject("Héros d'essai")).AddComponent<ControleDuHeros>();
            controle.reglages = reglagesDuHeros;
            controle.Placer(AILLEURS + Vector3.up);

            horloge = Poser(new GameObject("Morceau d'essai", typeof(AudioSource))).AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.couches = couches;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            horloge.FabriqueDesSorties = (c, audio) => new SortieMuette();
            source = new SourceAudioPosee { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True);
            controle.horloge = horloge;

            combo = Poser(new GameObject("Combo d'essai")).AddComponent<ComboDuHeros>();
            combo.heros = controle;
            combo.horloge = horloge;
            combo.reglages = couches;
            combo.Brancher();
            Physics.SyncTransforms();
            sorties = 0;
            departs.Clear();
        }

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in aDetruire)
                if (objet != null) Object.DestroyImmediate(objet);
            aDetruire.Clear();
        }

        GameObject Poser(GameObject objet)
        {
            aDetruire.Add(objet);
            return objet;
        }

        // Une salle dont le fichier dit `texte` : son cercle de départ à l'écart du héros, quatre entrées aux coins, et
        // une porte au nord.
        ControleDeLaSalle PoserLaSalle(string texte)
        {
            var objet = Poser(new GameObject("Salle d'essai"));
            objet.transform.position = AILLEURS;
            salle = objet.AddComponent<ControleDeLaSalle>();
            salle.reglages = reglages;
            var fichier = new TextAsset(texte);
            aDetruire.Add(fichier);
            salle.fichier = fichier;
            salle.catalogue = TroisEnnemisTests.CatalogueLivre();
            salle.heros = controle;
            salle.horloge = horloge;
            salle.matiereDuCercle = AssetDatabase.LoadAssetAtPath<Material>("Assets/Larsen/Rendu/Anneau.mat");
            salle.matiereDesEntrees = AssetDatabase.LoadAssetAtPath<Material>("Assets/Larsen/Rendu/Repere.mat");

            var depart = new GameObject("Départ");
            depart.transform.SetParent(objet.transform, false);
            depart.transform.localPosition = new Vector3(3.5f, 0, -3.5f);
            salle.depart = depart.transform;

            var coins = new[] { new Vector3(7, 0, 7), new Vector3(-7, 0, 7), new Vector3(7, 0, -7), new Vector3(-7, 0, -7) };
            salle.entrees = new Transform[ENTREES.Length];
            for (int i = 0; i < ENTREES.Length; i++)
            {
                var entree = new GameObject(ENTREES[i]);
                entree.transform.SetParent(objet.transform, false);
                entree.transform.localPosition = coins[i];
                salle.entrees[i] = entree.transform;
            }

            var battant = Poser(GameObject.CreatePrimitive(PrimitiveType.Cube));
            battant.name = "Porte d'essai";
            battant.transform.position = AILLEURS + new Vector3(0, 0.5f, 10);
            battant.transform.localScale = new Vector3(3, 1, 0.5f);
            porte = battant.AddComponent<Porte>();
            salle.porte = porte;

            salle.Sortir = () => sorties++;
            salle.UneVagueEstPartie += departs.Add;
            Physics.SyncTransforms();
            return salle;
        }

        // Pose l'horloge audio au temps `t` du morceau (un nombre de temps, fractions comprises), puis joue une image :
        // le combo, puis la salle.
        void Image(double t)
        {
            source.TempsDsp = horloge.Depart + t * DureeDUnTemps;
            combo.Actualiser();
            salle.Actualiser();
        }

        // Le héros entre dans le cercle au milieu du temps de l'entrée : la salle s'ouvre au temps suivant.
        void Ouvrir()
        {
            Image(TEMPS_DE_L_ENTREE);
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Attente), "la salle se lance sans que le héros soit dans le cercle");
            controle.Placer(salle.depart.position + Vector3.up);
            Image(TEMPS_DE_L_ENTREE + 0.5);
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat), "le héros dans le cercle ne lance pas la salle");
        }

        // Joue la salle image par image du temps `de` au temps `a` ; rend, pour chaque vague entrée, l'instant (en temps
        // du morceau) de la première image qui l'a vue.
        List<double> Jouer(double de, double a)
        {
            var vues = new List<double>();
            int parties = salle.VaguesParties;
            for (int i = 0; de + (double)i / IMAGES_PAR_TEMPS <= a; i++)
            {
                double t = de + (double)i / IMAGES_PAR_TEMPS;
                Image(t);
                for (; parties < salle.VaguesParties; parties++) vues.Add(t);
            }
            return vues;
        }

        // Fait tomber l'ennemi, comme un coup du héros qui lui retire toute sa vie. Un ennemi encore dans la neige ne se
        // touche pas : le test le frappe une fois sa sortie finie à l'horloge posée.
        void Abattre(ControleDeLEnnemi ennemi)
        {
            Assert.That(SalleLivreeEnEssai.FinirLaSortie(ennemi), Is.True, "l'ennemi frappé est encore dans la neige : le test le frappe trop tôt");
            ennemi.Encaisser(reglagesDuHeros, ennemi.reglages.pointsDeVie);
        }

        // Les temps que le pillard passe dans la neige à son entrée, lus dans son réglage livré.
        static int NeigeDuContact => SalleLivreeEnEssai.TempsDansLaNeige(TroisEnnemisTests.CatalogueLivre().Trouver("contact"));

        // ------------------------------- l'attente et l'ouverture

        [Test]
        public void TantQueLeHerosNEntrePasDansLeCercleRienNEntre()
        {
            PoserLaSalle(TROIS_VAGUES);
            int images = 0;
            for (double t = 0; t <= 120; t += 0.5)
            {
                Image(t);
                images++;
                Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Attente), "la salle se lance seule, au temps " + t);
            }
            Assert.That(images, Is.GreaterThan(100), "le relevé n'a pas d'image : il ne prouve rien");
            Assert.That(salle.EnnemisVivants, Is.EqualTo(0));
            Assert.That(salle.VaguesParties, Is.EqualTo(0));
            Assert.That(salle.TempsDOuverture, Is.EqualTo(-1));
            Assert.That(porte.Ouverte, Is.False);
            Assert.That(salle.GetComponentsInChildren<ControleDeLEnnemi>(true).Where(e => !e.EnReserve), Is.Empty, "un ennemi est posé dans la salle qui attend, hors de sa réserve");
        }

        [Test]
        public void LaSalleSOuvreSurLeTempsQuiSuitLEntreeDuHerosDansLeCercle()
        {
            PoserLaSalle(TROIS_VAGUES);
            Assert.That(salle.HerosDansLeCercle(), Is.False, "le héros part dans le cercle : le test ne prouve rien");
            Ouvrir();
            Assert.That(salle.TempsDOuverture, Is.EqualTo(OUVERTURE), "la salle ne s'ouvre pas sur le temps qui suit l'entrée dans le cercle");
            Assert.That(salle.EnnemisVivants, Is.EqualTo(0), "des ennemis entrent à l'image de l'ouverture");
        }

        [Test]
        public void LeRayonDuCercleVientDeLaDonnee()
        {
            PoserLaSalle(TROIS_VAGUES);
            controle.Placer(salle.depart.position + Vector3.up + Vector3.right * (reglages.rayonDuDepart + 0.1f));
            Image(TEMPS_DE_L_ENTREE);
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Attente), "le héros hors du cercle lance la salle");
            reglages.rayonDuDepart += 1;
            Image(TEMPS_DE_L_ENTREE + 0.5);
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat), "un cercle agrandi dans la donnée ne lance pas la salle");
        }

        [Test]
        public void SansMorceauQuiJoueLaSalleNeSeLancePas()
        {
            PoserLaSalle(TROIS_VAGUES);
            controle.Placer(salle.depart.position + Vector3.up);
            // Avant le premier échantillon du morceau.
            source.TempsDsp = horloge.Depart - 0.05;
            salle.Actualiser();
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Attente), "la salle se lance avant le premier échantillon du morceau");
            salle.horloge = null;
            salle.Actualiser();
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Attente), "la salle se lance sans morceau");
        }

        // ------------------------------- les vagues, à leurs instants

        // Rouge d'abord : chaque vague entre sur le temps que la donnée dit, jamais avant, au plus une image après.
        [Test]
        public void ChaqueVagueEntreSurLeTempsQueLaDonneeDit()
        {
            PoserLaSalle(TROIS_VAGUES);
            Ouvrir();
            var vues = Jouer(OUVERTURE, OUVERTURE + 24);

            Assert.That(vues, Has.Count.EqualTo(TEMPS_DES_TROIS_VAGUES.Length), "les trois vagues ne sont pas entrées");
            for (int i = 0; i < vues.Count; i++)
            {
                Assert.That(vues[i], Is.GreaterThanOrEqualTo(TEMPS_DES_TROIS_VAGUES[i]), "la vague " + (i + 1) + " entre avant son temps");
                Assert.That(vues[i], Is.LessThan(TEMPS_DES_TROIS_VAGUES[i] + 1.5 / IMAGES_PAR_TEMPS), "la vague " + (i + 1) + " entre plus d'une image après son temps");
            }
            Assert.That(departs.Select(d => d.Temps), Is.EqualTo(TEMPS_DES_TROIS_VAGUES), "les vagues ne partent pas sur les temps de la donnée");
            Assert.That(departs.Select(d => d.Indice), Is.EqualTo(new[] { 0, 1, 2 }));
            Assert.That(departs.Select(d => d.Cause), Has.All.EqualTo(CauseDuDepart.Temps));
        }

        // Le même relevé, jugé un temps plus tôt ou plus tard, est faux : la preuve peut échouer. Et un délai changé dans
        // le fichier déplace la vague.
        [Test]
        public void UnDelaiChangeDansLeFichierDeplaceLaVague()
        {
            PoserLaSalle(TROIS_VAGUES.Replace("apres 4", "apres 6"));
            Ouvrir();
            var vues = Jouer(OUVERTURE, OUVERTURE + 8);
            Assert.That(vues, Has.Count.EqualTo(1));
            Assert.That(vues[0], Is.GreaterThanOrEqualTo(OUVERTURE + 6), "la première vague entre encore à son ancien temps");
            Assert.That(vues[0], Is.LessThan(OUVERTURE + 6 + 1.5 / IMAGES_PAR_TEMPS));
            Assert.That(departs[0].Temps, Is.Not.EqualTo(TEMPS_DES_TROIS_VAGUES[0]), "le délai du fichier ne déplace pas la vague");
        }

        [Test]
        public void LesEnnemisDUneVagueSontCeuxDeLaDonneeALeursEntreesEtEveilles()
        {
            PoserLaSalle(TROIS_VAGUES);
            Ouvrir();
            Jouer(OUVERTURE, TEMPS_DES_TROIS_VAGUES[0]);
            Assert.That(salle.Ennemis.Select(e => e.reglages.type), Is.EqualTo(new[] { "contact", "contact" }));
            var catalogue = TroisEnnemisTests.CatalogueLivre();
            for (int i = 0; i < 2; i++)
            {
                var ennemi = salle.Ennemis[i];
                var entree = salle.entrees[i].position;
                Assert.That(ennemi.reglages, Is.SameAs(catalogue.Trouver("contact")), "l'ennemi n'a pas les réglages de son type");
                Assert.That(new Vector2(ennemi.transform.position.x, ennemi.transform.position.z), Is.EqualTo(new Vector2(entree.x, entree.z)), "l'ennemi n'entre pas par l'entrée qu'il nomme");
                Assert.That(ennemi.Eveille, Is.True, "l'ennemi d'une vague attend au lieu de venir");
                Assert.That(ennemi.heros, Is.SameAs(controle));
                Assert.That(ennemi.horloge, Is.SameAs(horloge));
                Assert.That(ennemi.Zone, Is.Not.Null, "l'ennemi d'une vague n'a pas de zone du danger");
                var versLeHeros = Vector3.ProjectOnPlane(controle.transform.position - ennemi.transform.position, Vector3.up);
                Assert.That(Vector3.Angle(ennemi.transform.forward, versLeHeros), Is.LessThan(1), "l'ennemi n'entre pas tourné vers le héros");
            }

            Jouer(TEMPS_DES_TROIS_VAGUES[0], TEMPS_DES_TROIS_VAGUES[2]);
            Assert.That(salle.Ennemis.Select(e => e.reglages.type), Is.EqualTo(new[] { "contact", "contact", "tireur", "lourd", "contact" }));
            Assert.That(salle.EnnemisVivants, Is.EqualTo(salle.Donnees.NombreDEnnemis));
        }

        [Test]
        public void SansEntreeNommeeLesEnnemisPrennentLesEntreesATourDeRole()
        {
            PoserLaSalle("vague apres 0 : contact contact contact contact contact\n");
            Ouvrir();
            Jouer(OUVERTURE, OUVERTURE + 1);
            Assert.That(salle.EnnemisVivants, Is.EqualTo(5));
            for (int i = 0; i < ENTREES.Length; i++)
            {
                var entree = salle.entrees[i].position;
                var ici = salle.Ennemis[i].transform.position;
                Assert.That(Vector2.Distance(new Vector2(ici.x, ici.z), new Vector2(entree.x, entree.z)), Is.LessThan(1e-3f), "l'ennemi " + i + " ne prend pas l'entrée " + ENTREES[i]);
            }
            // Le cinquième revient à la première entrée, à un écart du premier : ils ne naissent pas l'un dans l'autre.
            var premier = salle.Ennemis[0].transform.position;
            var cinquieme = salle.Ennemis[4].transform.position;
            Assert.That(Vector3.Distance(premier, cinquieme), Is.EqualTo(reglages.ecartALEntree).Within(1e-3f), "deux ennemis de la même entrée ne sont pas à l'écart de la donnée");
            Assert.That(reglages.ecartALEntree, Is.GreaterThan(2 * salle.Ennemis[0].reglages.rayonDuCorps), "l'écart à l'entrée laisse deux corps se chevaucher");
        }

        // Rouge d'abord : le pillard d'une vague sort de la neige. Du temps de son entrée jusqu'à `tempsDeLaMarque` temps plus
        // loin, seule sa marque se voit au sol, froide, sous sa place ; puis son corps monte du sol pendant `tempsDeLaSortie`
        // temps. Tout ce temps, son corps n'arrête rien, le coup du héros ne le touche pas et il n'a pas de zone. Sorti, il
        // est à sa place, se touche et sa marque s'efface. La vague suivante, partie par les ennemis restants, sort de la
        // neige pareil.
        [Test]
        public void LePillardDUneVagueSortDeLaNeigeAvantDeSeToucher()
        {
            var contact = TroisEnnemisTests.CatalogueLivre().Trouver("contact");
            Assert.That(contact.tempsDeLaMarque, Is.GreaterThan(0), "le pillard livré n'a pas de marque : le test ne prouve rien");
            Assert.That(contact.tempsDeLaSortie, Is.GreaterThan(0), "le pillard livré n'a pas de sortie : le test ne prouve rien");
            PoserLaSalle("vague apres 2 : contact@nord-est\nvague apres 64 restants 0 : contact@sud-est\n");
            Ouvrir();
            Jouer(OUVERTURE, OUVERTURE + 2);
            Assert.That(salle.VaguesParties, Is.EqualTo(1), "la première vague n'est pas entrée : le test ne prouve rien");
            var ennemi = salle.Ennemis[0];
            long entree = departs[0].Temps;
            long debut = entree + contact.tempsDeLaMarque;
            long fin = debut + contact.tempsDeLaSortie;
            var auSol = salle.entrees[0].position;
            float place = auSol.y + contact.hauteurDuCorps / 2;
            float dt = (float)(DureeDUnTemps / IMAGES_PAR_TEMPS);
            var matiere = salle.catalogue.matiereDeLaMarque;
            Assert.That(matiere, Is.Not.Null.And.Not.SameAs(salle.catalogue.matiereDuDanger), "la marque n'a pas de matière froide");

            int enMarque = 0, enSortie = 0;
            float derniere = float.NegativeInfinity;
            // Les images tombent au milieu de leur pas, jamais pile sur un temps : la borne de la marque se lit sans ambiguïté.
            for (int i = 1; entree + (i - 0.5) / IMAGES_PAR_TEMPS < fin; i++)
            {
                double t = entree + (i - 0.5) / IMAGES_PAR_TEMPS;
                Image(t);
                ennemi.Avancer(dt);
                string quand = "au temps " + t.ToString("0.###");
                Assert.That(ennemi.SortDuSol, Is.True, quand + " : l'ennemi est déjà sorti de la neige");
                Assert.That(ennemi.Touchable, Is.False, quand + " : l'ennemi se touche dans la neige");
                Assert.That(ennemi.CorpsDeLEnnemi.enabled, Is.False, quand + " : le corps de l'ennemi arrête le héros dans la neige");
                Assert.That(ennemi.Zone == null || !ennemi.Zone.Visible, Is.True, quand + " : l'ennemi a une zone dans la neige");
                Assert.That(ennemi.Marque, Is.Not.Null, quand + " : la marque ne se voit pas");
                Assert.That(ennemi.Marque.enabled, Is.True, quand + " : la marque est éteinte");
                Assert.That(ennemi.Marque.sharedMaterial, Is.SameAs(matiere), quand + " : la marque n'a pas sa matière froide");
                var marque = ennemi.Marque.transform.position;
                Assert.That(Vector2.Distance(new Vector2(marque.x, marque.z), new Vector2(auSol.x, auSol.z)), Is.LessThan(1e-3f), quand + " : la marque n'est pas sous l'entrée");
                Assert.That(marque.y, Is.EqualTo(auSol.y).Within(contact.hauteurDeLaZone), quand + " : la marque n'est pas au sol");
                var rendus = ennemi.GetComponentsInChildren<Renderer>(true);
                float y = ennemi.transform.position.y;
                if (t < debut)
                {
                    enMarque++;
                    Assert.That(rendus.Where(r => r.enabled), Is.Empty, quand + " : le corps se voit pendant la marque");
                }
                else
                {
                    enSortie++;
                    Assert.That(rendus.Any(r => r.enabled), Is.True, quand + " : le corps ne se voit pas pendant sa sortie");
                    Assert.That(y, Is.LessThan(place).And.GreaterThanOrEqualTo(place - contact.hauteurDuCorps - 1e-3f), quand + " : le corps n'est pas en train de monter du sol");
                    Assert.That(y, Is.GreaterThan(derniere), quand + " : le corps ne monte pas");
                    derniere = y;
                }
                int vie = (int)ennemi.Automate.PointsDeVie;
                ennemi.Encaisser(reglagesDuHeros, ennemi.reglages.pointsDeVie);
                Assert.That(ennemi.Automate.PointsDeVie, Is.EqualTo(vie), quand + " : le coup du héros touche l'ennemi dans la neige");
            }
            Assert.That(enMarque, Is.GreaterThan(0), "aucune image pendant la marque : le test ne prouve rien");
            Assert.That(enSortie, Is.GreaterThan(1), "aucune image pendant la sortie : le test ne prouve rien");

            Image(fin + 0.5 / IMAGES_PAR_TEMPS);
            ennemi.Avancer(dt);
            Assert.That(ennemi.SortDuSol, Is.False, "la sortie ne finit pas sur son temps");
            Assert.That(ennemi.Touchable, Is.True, "sorti de la neige, l'ennemi ne se touche pas");
            Assert.That(ennemi.CorpsDeLEnnemi.enabled, Is.True, "sorti de la neige, son corps n'arrête rien");
            Assert.That(ennemi.Marque == null, Is.True, "sorti de la neige, sa marque reste au sol");
            Assert.That(ennemi.transform.position.y, Is.EqualTo(place).Within(1e-4f), "sorti de la neige, l'ennemi n'est pas à sa place");
            Assert.That(ennemi.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled), Is.Not.Empty, "sorti de la neige, son corps ne se voit pas");

            // Abattu, il laisse partir la vague suivante par les ennemis restants : elle sort de la neige pareil.
            Abattre(ennemi);
            Image(fin + 0.5);
            Assert.That(salle.VaguesParties, Is.EqualTo(2), "la deuxième vague n'entre pas par les ennemis restants : le test ne prouve rien");
            Assert.That(departs[1].Cause, Is.EqualTo(CauseDuDepart.EnnemisRestants));
            var suivant = salle.Ennemis[0];
            Assert.That(suivant.SortDuSol, Is.True, "l'ennemi d'une vague partie par les ennemis restants ne sort pas de la neige");
            Assert.That(suivant.Marque, Is.Not.Null, "l'ennemi d'une vague partie par les ennemis restants n'a pas sa marque");
            Assert.That(suivant.Touchable, Is.False);
        }

        // Un type qui n'a pas de marque entre d'un coup, comme avant : le tireur se touche dès son entrée, sans marque.
        [Test]
        public void UnTypeSansMarqueEntreDUnCoup()
        {
            var tireur = TroisEnnemisTests.CatalogueLivre().Trouver("tireur");
            Assert.That(tireur.tempsDeLaMarque, Is.EqualTo(0), "le tireur livré a une marque : le test ne prouve rien");
            PoserLaSalle("vague apres 2 : tireur@nord-est\n");
            Ouvrir();
            Jouer(OUVERTURE, OUVERTURE + 2);
            var ennemi = salle.Ennemis[0];
            Assert.That(ennemi.SortDuSol, Is.False);
            Assert.That(ennemi.Touchable, Is.True, "le tireur ne se touche pas à son entrée");
            Assert.That(ennemi.Marque == null, Is.True, "le tireur a une marque");
            Assert.That(ennemi.CorpsDeLEnnemi.enabled, Is.True);
            Assert.That(ennemi.Eveille, Is.True);
        }

        // Rouge d'abord : une vague entre plus tôt, dès qu'il reste assez peu d'ennemis, sur le temps où le jeu le voit.
        [Test]
        public void UneVagueEntrePlusTotQuandIlResteAssezPeuDEnnemis()
        {
            PoserLaSalle("vague apres 4 : contact contact\nvague apres 64 restants 1 : tireur\n");
            Ouvrir();
            Jouer(OUVERTURE, OUVERTURE + 6);
            Assert.That(salle.VaguesParties, Is.EqualTo(1));

            // Les deux en vie : la seconde vague attend. Un tombe au milieu du temps 16 : elle entre aussitôt.
            Jouer(OUVERTURE + 6, 16);
            Assert.That(salle.VaguesParties, Is.EqualTo(1), "la seconde vague entre alors qu'il reste deux ennemis");
            Abattre(salle.Ennemis[0]);
            Image(16.5);
            Assert.That(salle.VaguesParties, Is.EqualTo(2), "la seconde vague n'entre pas quand il ne reste qu'un ennemi");
            Assert.That(departs[1].Cause, Is.EqualTo(CauseDuDepart.EnnemisRestants));
            Assert.That(departs[1].Temps, Is.EqualTo(16), "la vague entrée par les ennemis restants n'est pas rapportée au temps où le jeu l'a vue");
            Assert.That(salle.Ennemis.Select(e => e.reglages.type), Is.EqualTo(new[] { "contact", "tireur" }), "la suivante n'entre pas avant que la précédente soit finie");
        }

        // ------------------------------- un ennemi tombé ne revient pas

        [Test]
        public void UnEnnemiTombeNeRevientPas()
        {
            // L'archer, réglé « non » pour l'éclatement : son corps reste couché son temps. Le pillard, qui éclate en tombant,
            // a ses tests (`PillardEclateTests`).
            PoserLaSalle(VAGUES_D_ARCHERS);
            Ouvrir();
            var archer = TroisEnnemisTests.CatalogueLivre().Trouver("tireur");
            Assert.That(archer.eclateEnTombant, Is.False, "l'archer livré éclate en tombant : le test ne prouve rien");
            // Le coup tombe au quart du temps où sa sortie finit : le dernier temps atteint est celui-là.
            double sorti = TEMPS_DES_TROIS_VAGUES[0] + SalleLivreeEnEssai.TempsDansLaNeige(archer);
            Jouer(OUVERTURE, sorti);
            Image(sorti + 0.25);
            var tombe = salle.Ennemis[0];
            var zone = tombe.Zone.gameObject;
            Abattre(tombe);
            Assert.That(salle.EnnemisVivants, Is.EqualTo(1), "l'ennemi tombé compte encore parmi les vivants");
            Assert.That(salle.Ennemis, Has.No.Member(tombe));

            // Son corps reste à terre jusqu'au temps du coup plus son temps à terre, intouchable, sa zone éteinte ; à la
            // première image qui le passe, il est retiré de la salle, sa zone avec lui.
            Assert.That(archer.tempsDuCorpsATerre, Is.GreaterThan(0), "le corps à terre n'est pas réglé : le test ne prouve rien");
            double retire = sorti + archer.tempsDuCorpsATerre;
            Image(sorti + 0.5);
            Assert.That(tombe != null, Is.True, "le corps de l'ennemi tombé disparaît à l'image suivante");
            Assert.That(tombe.Touchable, Is.False, "l'ennemi tombé se touche encore");
            Assert.That(tombe.GetComponentsInChildren<Renderer>().Any(r => r.enabled), Is.True, "le corps de l'ennemi tombé ne se voit pas");
            Assert.That(tombe.Zone == null || !tombe.Zone.Visible, Is.True, "la zone de l'ennemi tombé se voit encore");
            Jouer(sorti + 0.75, retire - 1.0 / IMAGES_PAR_TEMPS);
            Assert.That(tombe != null, Is.True, "le corps de l'ennemi tombé est retiré avant son temps à terre");
            Image(retire + 1.0 / IMAGES_PAR_TEMPS);
            Assert.That(tombe == null, Is.True, "le corps de l'ennemi tombé reste après son temps à terre");
            Assert.That(zone == null, Is.True, "la zone de l'ennemi tombé reste au sol");

            // Il ne revient pas après ses temps de retour.
            int retour = archer.tempsAvantLeRetour;
            Jouer(sorti + 1, sorti + retour + 1);
            Assert.That(sorti + retour + 1, Is.LessThan(TEMPS_DES_TROIS_VAGUES[1]), "la deuxième vague entre pendant le relevé : il ne prouve rien");
            Assert.That(salle.EnnemisVivants, Is.EqualTo(1), "un ennemi tombé est revenu");
            Assert.That(salle.GetComponentsInChildren<ControleDeLEnnemi>(true).Count(e => !e.EnReserve), Is.EqualTo(1));
        }

        // Rouge d'abord : le corps d'un ennemi vivant arrête le héros qui marche droit sur lui ; tombé, le même corps,
        // encore là, se traverse, et le coup du héros ne le touche plus.
        [Test]
        public void LeHerosTraverseLeCorpsDUnTombeEtButeSurUnVivant()
        {
            PoserLaSalle("vague apres 0 : contact contact\n");
            Ouvrir();
            Jouer(OUVERTURE, OUVERTURE + NeigeDuContact + 0.25);
            Assert.That(salle.EnnemisVivants, Is.EqualTo(2), "les deux ennemis ne sont pas entrés : le test ne prouve rien");
            var vivant = salle.Ennemis[0];
            var tombe = salle.Ennemis[1];
            Assert.That(SalleLivreeEnEssai.FinirLaSortie(vivant), Is.True, "l'ennemi vivant est encore dans la neige : le test ne prouve rien");
            Abattre(tombe);
            Assert.That(tombe.Touchable, Is.False, "l'ennemi tombé se touche encore");
            Assert.That(Traverse(vivant), Is.False, "le héros traverse un ennemi vivant : le test ne prouve rien");
            Assert.That(Traverse(tombe), Is.True, "le héros bute sur le corps d'un ennemi tombé");
        }

        // Pose le héros à 2 m du corps de l'ennemi, puis le fait marcher par son corps, à pas de 0,1 m, sur 4 m droit à
        // travers lui : vrai s'il passe de l'autre côté.
        bool Traverse(ControleDeLEnnemi ennemi)
        {
            var centre = ennemi.transform.position;
            Assert.That(ennemi.CorpsDeLEnnemi.enabled, Is.True, "le corps de l'ennemi ne touche rien : le test ne prouve rien");
            // Posé sans éteindre son corps : la physique oublie les paires ignorées d'un corps éteint.
            controle.transform.position = new Vector3(centre.x - 2, controle.transform.position.y, centre.z);
            Physics.SyncTransforms();
            for (int i = 0; i < 40; i++) controle.Corps.Move(Vector3.right * 0.1f);
            return controle.transform.position.x > centre.x + 1;
        }

        // ------------------------------- la porte

        // Rouge d'abord : la porte ne s'ouvre pas tant qu'un ennemi vit.
        [Test]
        public void LaPorteNeSOuvrePasTantQuUnEnnemiVit()
        {
            PoserLaSalle(TROIS_VAGUES);
            Ouvrir();
            Jouer(OUVERTURE, TEMPS_DES_TROIS_VAGUES[2] + 4);
            Assert.That(salle.VaguesParties, Is.EqualTo(3), "les trois vagues ne sont pas parties : le test ne prouve rien");
            Assert.That(porte.Ouverte, Is.False, "la porte s'ouvre alors que tous les ennemis vivent");

            double t = TEMPS_DES_TROIS_VAGUES[2] + 5;
            while (salle.EnnemisVivants > 1)
            {
                Abattre(salle.Ennemis[0]);
                Image(t += 0.25);
                Assert.That(porte.Ouverte, Is.False, "la porte s'ouvre alors qu'il reste " + salle.EnnemisVivants + " ennemi(s)");
                Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat));
                Assert.That(porte.GetComponent<Collider>().enabled, Is.True, "la porte fermée ne retient plus le héros");
            }

            Abattre(salle.Ennemis[0]);
            Image(t += 0.25);
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Nettoyee), "le dernier ennemi tombé, la salle n'est pas nettoyée");
            Assert.That(porte.Ouverte, Is.True, "le dernier ennemi tombé, la porte ne s'ouvre pas");
            Assert.That(porte.GetComponent<Collider>().enabled, Is.False, "la porte ouverte arrête encore le héros");
            // Son corps s'ouvre à cette image ; elle, elle s'efface ensuite, en `tempsDOuvertureDeLaPorte` temps du morceau.
            Assert.That(porte.GetComponent<Renderer>().enabled, Is.True, "la porte s'efface d'un coup : son rendu est éteint à l'image du nettoyage");
            Assert.That(porte.EnEffacement, Is.True, "la porte ouverte ne s'efface pas en un temps");
            Assert.That(reglages.tempsDOuvertureDeLaPorte, Is.GreaterThan(0), "le temps d'effacement n'est pas réglé : le test ne prouve rien");

            double nettoyee = t;
            double pas = 1.0 / IMAGES_PAR_TEMPS;
            double echeance = nettoyee + reglages.tempsDOuvertureDeLaPorte;
            var depart = porte.transform.position;
            float derniere = depart.y;
            int auMilieu = 0;
            for (double k = nettoyee + pas; k < echeance - pas / 2; k += pas)
            {
                Image(k);
                Assert.That(porte.Ouverte, Is.True);
                Assert.That(porte.GetComponent<Collider>().enabled, Is.False, "la porte qui s'efface arrête de nouveau le héros au temps " + k);
                Assert.That(porte.EnEffacement, Is.True, "la porte a fini de s'effacer avant son temps, au temps " + k);
                Assert.That(porte.GetComponent<Renderer>().enabled, Is.True, "la porte s'éteint avant la fin de son effacement, au temps " + k);
                Assert.That(porte.transform.position.y, Is.LessThan(derniere), "la porte ne s'enfonce pas, au temps " + k);
                derniere = porte.transform.position.y;
                auMilieu++;
            }
            Assert.That(auMilieu, Is.GreaterThan(0), "aucune image ne tombe au milieu de l'effacement : le test ne prouve rien");

            Image(echeance + pas);
            Assert.That(porte.EnEffacement, Is.False, "la porte s'efface encore passé son temps");
            Assert.That(porte.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled).Select(r => r.name), Is.Empty, "la porte effacée se voit encore");
            Assert.That(porte.transform.position, Is.EqualTo(depart), "la porte effacée ne reprend pas sa position de départ");
            Assert.That(porte.GetComponent<Collider>().enabled, Is.False, "la porte effacée arrête de nouveau le héros");
        }

        // Rouge d'abord : la porte ouverte deux fois à la même image (la salle, puis la run) ne repart pas à zéro.
        [Test]
        public void OuvrirDeuxFoisLaPorteNeRelanceNiSonEffacementNiSonDepart()
        {
            PoserLaSalle(TROIS_VAGUES);
            Image(TEMPS_DE_L_ENTREE);
            porte.Ouvrir(horloge, reglages.tempsDOuvertureDeLaPorte);
            Assert.That(porte.EnEffacement, Is.True);
            Image(TEMPS_DE_L_ENTREE + 0.5);
            var enfoncee = porte.transform.position;
            Assert.That(porte.PartDeLEffacement, Is.GreaterThan(0).And.LessThan(1));
            porte.Ouvrir(horloge, reglages.tempsDOuvertureDeLaPorte);
            Assert.That(porte.transform.position, Is.EqualTo(enfoncee), "la porte rouverte repart de sa position de départ");
            porte.Avancer();
            Assert.That(porte.transform.position, Is.EqualTo(enfoncee), "deux appels dans la même image ne donnent pas le même résultat");
        }

        // Tous les ennemis tombés entre deux vagues, la porte reste fermée : une vague n'est pas encore partie.
        [Test]
        public void LaPorteNeSOuvrePasTantQuUneVagueNEstPasPartie()
        {
            PoserLaSalle(TROIS_VAGUES);
            Ouvrir();
            double sorti = TEMPS_DES_TROIS_VAGUES[0] + NeigeDuContact;
            Jouer(OUVERTURE, sorti);
            foreach (var ennemi in salle.Ennemis.ToList()) Abattre(ennemi);
            Jouer(sorti + 0.25, sorti + 2);
            Assert.That(sorti + 2, Is.LessThan(TEMPS_DES_TROIS_VAGUES[1]), "la deuxième vague entre pendant le relevé : il ne prouve rien");
            Assert.That(salle.EnnemisVivants, Is.EqualTo(0));
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat), "la salle est nettoyée alors que deux vagues ne sont pas parties");
            Assert.That(porte.Ouverte, Is.False);
        }

        [Test]
        public void FranchirLaPorteOuverteSortDeLaSalleUneFois()
        {
            PoserLaSalle("vague apres 0 : contact\n");
            Ouvrir();
            // L'ennemi entré à l'ouverture se frappe une fois sorti de la neige.
            double sorti = OUVERTURE + NeigeDuContact;
            Jouer(OUVERTURE, sorti + 1);
            var auDela = porte.transform.position + Vector3.forward * 1.5f;

            // Fermée : passer derrière elle (un test peut tout) ne sort pas de la salle.
            controle.Placer(auDela);
            Image(sorti + 2);
            Assert.That(sorties, Is.EqualTo(0), "le héros sort par une porte fermée");
            controle.Placer(salle.depart.position + Vector3.up);

            Abattre(salle.Ennemis[0]);
            Image(sorti + 3);
            Assert.That(porte.Ouverte, Is.True);
            Assert.That(sorties, Is.EqualTo(0), "la salle fait sortir le héros sans qu'il franchisse la porte");

            // Devant la porte, puis à côté d'elle au-delà du mur : toujours dans la salle.
            controle.Placer(porte.transform.position - Vector3.forward * 1.5f);
            Image(sorti + 4);
            Assert.That(sorties, Is.EqualTo(0));
            controle.Placer(auDela + Vector3.right * 4);
            Image(sorti + 5);
            Assert.That(sorties, Is.EqualTo(0), "le héros sort en passant à côté de la porte");

            controle.Placer(auDela);
            Image(sorti + 6);
            Image(sorti + 7);
            Assert.That(sorties, Is.EqualTo(1), "franchir la porte ouverte ne sort pas de la salle, ou en sort deux fois");
        }

        // ------------------------------- la pause, le combo

        // Rouge d'abord : pendant une pause de quarante temps, aucune vague n'entre ; à la reprise, la vague entre après
        // les temps de combat qui lui restaient.
        [Test]
        public void PendantUnePauseAucuneVagueNEntreEtSesTempsNeComptentPas()
        {
            PoserLaSalle(TROIS_VAGUES);
            Ouvrir();
            Jouer(OUVERTURE, OUVERTURE + 2);
            controle.SuspendreLeCombat(true);
            const int PAUSE = 40;
            var pendant = Jouer(OUVERTURE + 2, OUVERTURE + 2 + PAUSE);
            Assert.That(pendant, Is.Empty, "une vague entre pendant la pause");
            Assert.That(salle.EnnemisVivants, Is.EqualTo(0));

            controle.SuspendreLeCombat(false);
            var apres = Jouer(OUVERTURE + 2 + PAUSE, OUVERTURE + 8 + PAUSE);
            Assert.That(apres, Has.Count.EqualTo(1), "la reprise ne fait pas entrer la première vague");
            // Il restait deux temps de combat avant la première vague.
            Assert.That(apres[0], Is.GreaterThanOrEqualTo(TEMPS_DES_TROIS_VAGUES[0] + PAUSE - 1.0 / IMAGES_PAR_TEMPS), "la vague entre avant le reste de son délai");
            Assert.That(apres[0], Is.LessThan(TEMPS_DES_TROIS_VAGUES[0] + PAUSE + 1), "la vague entre plus d'un temps après le reste de son délai");
            Assert.That(salle.TempsSuspendus, Is.EqualTo(PAUSE).Within(1));
        }

        // Le même montage sans pause : la vague entre pendant ces quarante temps. La preuve de la pause peut échouer.
        [Test]
        public void SansPauseLaVagueEntrePendantCesTemps()
        {
            PoserLaSalle(TROIS_VAGUES);
            Ouvrir();
            Assert.That(Jouer(OUVERTURE, OUVERTURE + 42), Is.Not.Empty);
        }

        [Test]
        public void LeHerosTombeArreteLaSalle()
        {
            PoserLaSalle(TROIS_VAGUES);
            Ouvrir();
            Jouer(OUVERTURE, OUVERTURE + 2);
            controle.Recevoir(reglagesDuHeros.pointsDeVie);
            Assert.That(Jouer(OUVERTURE + 2, OUVERTURE + 30), Is.Empty, "une vague entre alors que le héros est tombé");
        }

        // Le combo, l'intensité et les couches du morceau continuent d'une vague à l'autre : l'entrée d'une vague ne les
        // touche pas. Six parades sur le temps montent le combo ; des cibles touchées, juste avant l'entrée de la vague, font
        // monter l'intensité au-delà du troisième seuil.
        [Test]
        public void LeComboLIntensiteEtLesCouchesContinuentDUneVagueALAutre()
        {
            PoserLaSalle(TROIS_VAGUES);
            Ouvrir();
            Jouer(OUVERTURE, TEMPS_DES_TROIS_VAGUES[1] - 6);
            // Six gestes justes, un par temps, jusqu'au temps où la deuxième vague entre.
            for (int i = 6; i >= 1; i--)
            {
                long sur = TEMPS_DES_TROIS_VAGUES[1] - i;
                Image(sur);
                Assert.That(controle.Commander(ActionDuHeros.Parade), Is.True);
                for (int pas = 0; pas < 2000 && controle.Automate.Etat != EtatDuHeros.Libre; pas++) controle.Avancer(0.01f);
                Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre), "le héros ne redevient pas libre");
            }
            Image(TEMPS_DES_TROIS_VAGUES[1] - 0.5);
            Assert.That(combo.Valeur, Is.EqualTo(6), "six gestes justes ne montent pas le combo à six : le test ne prouve rien");

            // L'intensité monte au-delà du troisième seuil, au temps posé : bien avant la retombée, qui attend son délai.
            int seuil = couches.seuils[2];
            for (int k = 0; k < couches.intensiteMaximale && combo.Intensite.Valeur < seuil; k++) combo.Signaler(EvenementDuCombat.CibleTouchee);
            Assert.That(combo.Intensite.Valeur, Is.GreaterThanOrEqualTo(seuil), "l'intensité n'atteint pas le troisième seuil : le test ne prouve rien");
            Assert.That(couches.tempsAvantLaRetombee, Is.GreaterThan(1), "la retombée est immédiate : le test ne prouve rien");
            int valeurAvant = combo.Valeur;
            int intensiteAvant = combo.Intensite.Valeur;
            int couchesAvant = horloge.PlanDesCouches.CouchesVoulues;
            Assert.That(couchesAvant, Is.GreaterThan(1), "l'intensité n'ouvre aucune couche : le test ne prouve rien");

            Image(TEMPS_DES_TROIS_VAGUES[1]);
            Assert.That(salle.VaguesParties, Is.EqualTo(2), "la deuxième vague n'est pas entrée : le test ne prouve rien");
            Assert.That(combo.Valeur, Is.EqualTo(valeurAvant), "l'entrée d'une vague remet le combo à zéro");
            Assert.That(combo.Intensite.Valeur, Is.EqualTo(intensiteAvant), "l'entrée d'une vague change l'intensité");
            Assert.That(horloge.PlanDesCouches.CouchesVoulues, Is.EqualTo(couchesAvant), "l'entrée d'une vague fait retomber le morceau");
        }

        // ------------------------------- le compte et les entrées allumées

        // Une salle dont chaque vague entre deux fois `tempsDAllumageDesEntrees` temps après la précédente (après
        // l'ouverture pour la première) : chaque compte a des temps où ses entrées ne s'allument pas encore, puis ceux où
        // elles s'allument.
        int Compte => reglages.tempsDAllumageDesEntrees * 2;
        string SalleQuiCompte => "vague apres " + Compte + " : contact@nord-est contact@nord-ouest\nvague apres " + Compte + " : tireur@sud-est\n";

        static Renderer RepereDe(Transform entree) => entree.GetComponentInChildren<Renderer>(true);

        // Rouge d'abord : le compte dit les temps qui restent avant la première vague, d'après sa donnée, un de moins à
        // chaque temps de combat ; il se tait hors du combat.
        [Test]
        public void LeCompteAvanceDUnParTempsDeCombat()
        {
            PoserLaSalle(SalleQuiCompte);
            Image(TEMPS_DE_L_ENTREE);
            Assert.That(salle.TempsAvantLaProchaineVague, Is.EqualTo(-1), "la salle qui attend compte déjà");
            Ouvrir();
            Assert.That(salle.TempsAvantLaProchaineVague, Is.EqualTo(Compte), "à l'image qui lance la salle, le compte n'est pas le délai de la première vague");
            for (int k = 0; k < Compte; k++)
            {
                Image(OUVERTURE + k + 0.5);
                Assert.That(salle.VaguesParties, Is.EqualTo(0));
                Assert.That(salle.TempsAvantLaProchaineVague, Is.EqualTo(Compte - k), "au temps " + (OUVERTURE + k) + ", le compte est faux");
            }
            Image(OUVERTURE + Compte);
            Assert.That(salle.VaguesParties, Is.EqualTo(1), "la vague n'entre pas quand le compte arrive à zéro");
            Assert.That(salle.TempsAvantLaProchaineVague, Is.EqualTo(Compte), "la vague entrée, le compte ne passe pas à la suivante");

            Jouer(OUVERTURE + Compte, OUVERTURE + Compte + Compte);
            Assert.That(salle.VaguesParties, Is.EqualTo(2));
            Assert.That(salle.TempsAvantLaProchaineVague, Is.EqualTo(-1), "toutes les vagues parties, le compte parle encore");
        }

        // Rouge d'abord : pendant une pause de quarante temps, le compte ne bouge pas ; à la reprise, il repart d'où il en
        // était, un de moins par temps.
        [Test]
        public void UnePauseDeQuaranteTempsNeFaitPasAvancerLeCompte()
        {
            PoserLaSalle(SalleQuiCompte);
            Ouvrir();
            Image(OUVERTURE + 2.5);
            Assert.That(salle.TempsAvantLaProchaineVague, Is.EqualTo(Compte - 2));
            controle.SuspendreLeCombat(true);
            const int PAUSE = 40;
            Image(OUVERTURE + 3.5);
            long figee = salle.TempsAvantLaProchaineVague;
            Assert.That(figee, Is.InRange(Compte - 3, Compte - 2), "la pause ouverte change le compte");
            for (double t = OUVERTURE + 3.5; t <= OUVERTURE + 3.5 + PAUSE; t += 0.25)
            {
                Image(t);
                Assert.That(salle.TempsAvantLaProchaineVague, Is.EqualTo(figee), "le compte avance pendant la pause, au temps " + t);
            }
            controle.SuspendreLeCombat(false);
            Image(OUVERTURE + 4.5 + PAUSE);
            Assert.That(salle.TempsAvantLaProchaineVague, Is.EqualTo(figee), "la reprise mange un temps du compte");
            Image(OUVERTURE + 5.5 + PAUSE);
            Assert.That(salle.TempsAvantLaProchaineVague, Is.EqualTo(figee - 1), "le compte ne repart pas à la reprise");
            Assert.That(salle.VaguesParties, Is.EqualTo(0), "la vague est entrée pendant la pause");
        }

        // La phrase du compte que dit le bandeau d'une salle sans run : « Vague 1 dans <temps> temps ».
        static string PhraseDuCompte(long temps) => "Vague 1 dans " + temps + " temps";

        // Rouge d'abord : le bandeau dit le compte, se tait pendant une pause de quarante temps (le jeu suspend le combat et
        // coupe les entrées), redit à la reprise la phrase d'avant la pause, puis un de moins au temps suivant ; la relance
        // le cache de nouveau, la salle attendant sans run.
        [Test]
        public void LeBandeauSeTaitPendantLaPauseEtRedisLeCompteALaReprise()
        {
            PoserLaSalle(SalleQuiCompte);
            var bandeau = Poser(new GameObject("Bandeau d'essai")).AddComponent<BandeauDeLArene>();
            bandeau.heros = controle;
            bandeau.salle = salle;
            string Dit(double t)
            {
                Image(t);
                bandeau.Actualiser();
                return bandeau.Phrase;
            }
            Ouvrir();
            Assert.That(Dit(OUVERTURE + 0.5), Is.EqualTo(PhraseDuCompte(Compte)));
            Assert.That(Dit(OUVERTURE + 1.5), Is.EqualTo(PhraseDuCompte(Compte - 1)));
            // La dernière image avant la pause, à l'instant même où elle s'ouvre : la phrase à retrouver à la reprise.
            string avantLaPause = Dit(OUVERTURE + 2.5);
            Assert.That(avantLaPause, Is.EqualTo(PhraseDuCompte(Compte - 2)));

            controle.SuspendreLeCombat(true);
            controle.CouperLesEntrees(true);
            const int PAUSE = 40;
            for (double t = OUVERTURE + 2.5; t <= OUVERTURE + 2.5 + PAUSE; t += 0.5)
                Assert.That(Dit(t), Is.EqualTo(""), "le bandeau parle sous la pause, au temps " + t);
            Assert.That(bandeau.Visible, Is.False);

            controle.SuspendreLeCombat(false);
            controle.CouperLesEntrees(false);
            double reprise = OUVERTURE + 2.5 + PAUSE;
            Assert.That(Dit(reprise), Is.EqualTo(avantLaPause), "à la reprise, le bandeau ne redit pas la phrase d'avant la pause");
            Assert.That(Dit(reprise + 1), Is.EqualTo(PhraseDuCompte(Compte - 3)), "le compte ne repart pas au temps suivant");
            Assert.That(salle.VaguesParties, Is.EqualTo(0), "la salle est entrée pendant la pause");

            salle.Remettre();
            bandeau.Actualiser();
            Assert.That(bandeau.Phrase, Is.EqualTo(""), "la relance ne remet pas le bandeau sur son attente : sans run, il se tait");
            Assert.That(bandeau.Visible, Is.False);
        }

        // Rouge d'abord : les entrées de la vague due s'allument sur ses derniers temps, et pas avant, dans la matière du
        // cercle ; elles s'éteignent quand elle entre. Les autres entrées restent éteintes.
        [Test]
        public void LesEntreesDeLaVagueDueSAllumentSurSesDerniersTempsEtPasAvant()
        {
            PoserLaSalle(SalleQuiCompte);
            Ouvrir();
            var attendues = new[] { salle.entrees[0], salle.entrees[1] };
            Assert.That(attendues.Select(e => e.name), Is.EqualTo(new[] { "nord-est", "nord-ouest" }));
            int eteintes = 0, allumees = 0;
            for (int i = 0; OUVERTURE + (double)i / IMAGES_PAR_TEMPS < OUVERTURE + Compte; i++)
            {
                Image(OUVERTURE + (double)i / IMAGES_PAR_TEMPS);
                long reste = salle.TempsAvantLaProchaineVague;
                bool due = reste >= 1 && reste <= reglages.tempsDAllumageDesEntrees;
                if (due)
                {
                    allumees++;
                    Assert.That(salle.EntreesAllumees, Is.EquivalentTo(attendues), "à " + reste + " temps de la vague, ses entrées ne sont pas allumées");
                    Assert.That(salle.PointsAReperer, Is.EquivalentTo(attendues), "les entrées allumées ne sont pas à repérer");
                }
                else
                {
                    eteintes++;
                    Assert.That(salle.EntreesAllumees, Is.Empty, "à " + reste + " temps de la vague, ses entrées s'allument déjà");
                }
                foreach (var entree in salle.entrees)
                {
                    var attendue = due && attendues.Contains(entree) ? salle.matiereDuCercle : salle.matiereDesEntrees;
                    Assert.That(RepereDe(entree).sharedMaterial, Is.SameAs(attendue), "le repère de " + entree.name + " n'a pas sa matière, à " + reste + " temps de la vague");
                }
            }
            Assert.That(eteintes, Is.GreaterThan(0), "aucune image avant l'allumage : le test ne prouve rien");
            Assert.That(allumees, Is.GreaterThan(0), "aucune image allumée : le test ne prouve rien");
            Assert.That(salle.matiereDuCercle, Is.Not.SameAs(salle.matiereDesEntrees), "une entrée allumée ne se distingue pas");

            Image(OUVERTURE + Compte);
            Assert.That(salle.VaguesParties, Is.EqualTo(1));
            Assert.That(salle.EntreesAllumees, Is.Empty, "la vague entrée, ses entrées restent allumées");
            Assert.That(salle.entrees.Select(e => RepereDe(e).sharedMaterial), Has.All.SameAs(salle.matiereDesEntrees));
            Assert.That(salle.PointsAReperer, Is.EquivalentTo(salle.Ennemis.Select(e => e.transform)), "les ennemis entrés ne sont pas à repérer");
        }

        // Rouge d'abord : sur la salle livrée, les entrées de la première vague restent allumées de l'ouverture à son
        // entrée, tout le compte, et le bandeau dit « par les disques allumés » ; avec `tempsDAllumageDesEntrees` à 4,
        // aucune entrée n'est allumée à huit temps du départ.
        [Test]
        public void SurLaSalleLivreeLesEntreesDeLaPremiereVagueSontAllumeesDeLOuvertureASonEntreeEtLeBandeauLesNomme()
        {
            PoserLaSalle(PremierCoupTests.TexteLivre());
            var bandeau = Poser(new GameObject("Bandeau d'essai")).AddComponent<BandeauDeLArene>();
            bandeau.heros = controle;
            bandeau.salle = salle;
            Ouvrir();

            var premiere = salle.Donnees.Vagues[0];
            var noms = premiere.Ennemis.Select(e => e.Entree).Distinct().ToList();
            Assert.That(noms, Is.Not.Empty, "la première vague de la salle livrée ne nomme aucune entrée : le test ne prouve rien");
            Assert.That(noms, Has.None.Null, "un ennemi de la première vague ne nomme pas son entrée");
            var attendues = noms.Select(nom => salle.entrees.Single(e => e.name == nom)).ToList();
            Assert.That(salle.TempsAvantLaProchaineVague, Is.EqualTo(premiere.TempsApres), "à l'ouverture, le compte n'est pas le délai de la première vague");
            Assert.That(salle.EntreesAllumees, Is.EquivalentTo(attendues), "à l'image qui lance la salle, les entrées de la première vague ne sont pas allumées");

            int images = 0;
            for (int i = 0; OUVERTURE + (double)i / IMAGES_PAR_TEMPS < OUVERTURE + premiere.TempsApres; i++)
            {
                Image(OUVERTURE + (double)i / IMAGES_PAR_TEMPS);
                images++;
                long reste = salle.TempsAvantLaProchaineVague;
                string quand = "à " + reste + " temps de la première vague";
                Assert.That(salle.VaguesParties, Is.EqualTo(0), "la première vague est entrée avant la fin du compte");
                Assert.That(reste, Is.GreaterThanOrEqualTo(1), "le compte est tombé sous 1 avant l'entrée de la première vague");
                Assert.That(salle.EntreesAllumees, Is.EquivalentTo(attendues), "les entrées de la première vague ne sont pas allumées, " + quand);
                foreach (var entree in salle.entrees)
                {
                    var attendue = attendues.Contains(entree) ? salle.matiereDuCercle : salle.matiereDesEntrees;
                    Assert.That(RepereDe(entree).sharedMaterial, Is.SameAs(attendue), "le repère de " + entree.name + " n'a pas sa matière, " + quand);
                }
                bandeau.Actualiser();
                Assert.That(bandeau.Phrase, Is.EqualTo(PhraseDuCompte(reste)), "le bandeau ne dit pas le compte, " + quand);
            }
            Assert.That(images, Is.GreaterThanOrEqualTo(premiere.TempsApres * IMAGES_PAR_TEMPS), "le relevé n'a pas un temps d'images par temps du compte : il ne prouve rien");
            Assert.That(salle.matiereDuCercle, Is.Not.SameAs(salle.matiereDesEntrees), "une entrée allumée ne se distingue pas");

            Image(OUVERTURE + premiere.TempsApres);
            Assert.That(salle.VaguesParties, Is.EqualTo(1), "la première vague n'entre pas sur son temps");
            Assert.That(salle.EntreesAllumees, Is.Empty, "la vague entrée, ses entrées restent allumées");
        }

        // La relance éteint les entrées allumées et le compte.
        [Test]
        public void LaRelanceEteintLesEntreesEtLeCompte()
        {
            PoserLaSalle(SalleQuiCompte);
            Ouvrir();
            Image(OUVERTURE + Compte - 1);
            Assert.That(salle.EntreesAllumees, Is.Not.Empty, "rien n'est allumé avant la relance : le test ne prouve rien");
            salle.Remettre();
            Assert.That(salle.EntreesAllumees, Is.Empty, "la relance laisse des entrées allumées");
            Assert.That(salle.entrees.Select(e => RepereDe(e).sharedMaterial), Has.All.SameAs(salle.matiereDesEntrees));
            Assert.That(salle.TempsAvantLaProchaineVague, Is.EqualTo(-1), "la relance laisse un compte");
            Assert.That(salle.PointsAReperer, Is.Empty);
        }

        // Une vague partie par les ennemis restants entre sans compte : ses entrées ne se sont jamais allumées.
        [Test]
        public void UneVaguePartieParLesEnnemisRestantsEntreSansAllumerSesEntrees()
        {
            PoserLaSalle("vague apres 0 : contact contact\nvague apres 64 restants 1 : tireur@sud-est\n");
            Ouvrir();
            bool allumee = false;
            for (double t = OUVERTURE; t < 16; t += 1.0 / IMAGES_PAR_TEMPS)
            {
                Image(t);
                allumee |= salle.EntreesAllumees.Count > 0;
            }
            Abattre(salle.Ennemis[0]);
            Image(16.5);
            allumee |= salle.EntreesAllumees.Count > 0;
            Assert.That(salle.VaguesParties, Is.EqualTo(2), "la seconde vague n'entre pas : le test ne prouve rien");
            Assert.That(departs[1].Cause, Is.EqualTo(CauseDuDepart.EnnemisRestants));
            Assert.That(allumee, Is.False, "une entrée s'est allumée pour une vague partie par les ennemis restants");
        }

        // ------------------------------- ce que l'écran dit de la salle

        [Test]
        public void LeBandeauSuitLaSalleDeLAttenteALaPorteOuverte()
        {
            PoserLaSalle(TROIS_VAGUES);
            var bandeau = Poser(new GameObject("Bandeau d'essai")).AddComponent<BandeauDeLArene>();
            bandeau.heros = controle;
            bandeau.salle = salle;

            Image(TEMPS_DE_L_ENTREE);
            bandeau.Actualiser();
            Assert.That(bandeau.Phrase, Is.EqualTo(""), "la salle attend sans run : le bandeau ne dit rien");
            Assert.That(bandeau.Visible, Is.False, "la salle attend sans run : le bandeau se montre");
            Ouvrir();
            bandeau.Actualiser();
            // Le compte part du délai de la première vague, pris dans la donnée, et perd un par temps jusqu'à son entrée.
            long avantLaPremiere = salle.Donnees.Vagues[0].TempsApres;
            for (int k = 0; k < avantLaPremiere; k++)
            {
                Image(OUVERTURE + k + 0.5);
                bandeau.Actualiser();
                Assert.That(salle.VaguesParties, Is.EqualTo(0), "la première vague est entrée avant la fin du compte");
                Assert.That(bandeau.Phrase, Is.EqualTo(PhraseDuCompte(avantLaPremiere - k)),
                    "la salle lancée, le bandeau ne compte pas les temps avant la première vague, au temps " + (OUVERTURE + k));
            }

            double t = OUVERTURE;
            for (int i = 0; i < TEMPS_DES_TROIS_VAGUES.Length; i++)
            {
                Jouer(t, TEMPS_DES_TROIS_VAGUES[i]);
                t = TEMPS_DES_TROIS_VAGUES[i];
                bandeau.Actualiser();
                Assert.That(bandeau.Phrase, Is.EqualTo("Vague " + (i + 1) + " sur 3"), "le bandeau ne dit pas la vague où l'on en est");
                Assert.That(bandeau.Texte.text, Is.EqualTo(bandeau.Phrase));
            }

            // Le pillard de la dernière vague se frappe une fois sorti de la neige.
            Jouer(t, t + NeigeDuContact);
            t += NeigeDuContact;
            foreach (var ennemi in salle.Ennemis.ToList()) Abattre(ennemi);
            Image(t + 1);
            bandeau.Actualiser();
            Assert.That(bandeau.Phrase, Is.EqualTo("Nettoyée"), "la salle nettoyée, le bandeau ne le dit pas");

            controle.Recevoir(reglagesDuHeros.pointsDeVie);
            bandeau.Actualiser();
            Assert.That(bandeau.Phrase, Is.EqualTo(""), "le héros tombé, le bandeau parle sous l'écran de mort");
        }

        // Le panneau des commandes sans run reliée : pendant que la salle se joue, il ne laisse que le rappel de la pause, et
        // revient entier la salle nettoyée.
        [Test]
        public void PendantLeCombatLePanneauNeLaisseQueLeRappelDeLaPauseEtRevientALaFin()
        {
            PoserLaSalle("vague apres 2 : contact\n");
            var panneau = Poser(new GameObject("Panneau d'essai")).AddComponent<PanneauDesCommandes>();
            panneau.heros = controle;
            panneau.salle = salle;
            panneau.NomDeLaTouche = touche => touche;
            panneau.Fabriquer();

            Image(TEMPS_DE_L_ENTREE);
            panneau.Actualiser();
            Assert.That(panneau.Visible, Is.True, "le panneau ne se montre pas alors que la salle attend");
            Assert.That(panneau.RappelVisible, Is.False, "la salle attend, le rappel se voit avec le panneau");
            Ouvrir();
            panneau.Actualiser();
            Assert.That(panneau.Visible, Is.False, "le panneau reste sur le combat");
            VoirLeRappelSeul(panneau);
            // Le pillard entré au temps 2 se frappe une fois sorti de la neige.
            Jouer(OUVERTURE, OUVERTURE + 3 + NeigeDuContact);
            panneau.Actualiser();
            Assert.That(panneau.Visible, Is.False);
            VoirLeRappelSeul(panneau);

            Abattre(salle.Ennemis[0]);
            Image(OUVERTURE + 4 + NeigeDuContact);
            panneau.Actualiser();
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Nettoyee));
            Assert.That(panneau.Visible, Is.True, "la salle nettoyée, le panneau ne revient pas");
            Assert.That(panneau.RappelVisible, Is.False, "la salle nettoyée, le rappel reste");
            Assert.That(panneau.Fond.enabled, Is.True, "la salle nettoyée, le fond du panneau ne revient pas");
            Assert.That(panneau.Icones.Select(i => i.image.enabled), Has.All.True, "la salle nettoyée, une icône du panneau reste cachée");
        }

        // Pendant le combat : la rangée repliée se voit, ses icônes allumées ; le fond et chaque icône du panneau entier sont
        // éteints.
        static void VoirLeRappelSeul(PanneauDesCommandes panneau)
        {
            Assert.That(panneau.RappelVisible, Is.True, "pendant le combat, la rangée repliée ne se voit pas");
            Assert.That(panneau.IconesDuRappel, Is.Not.Empty);
            Assert.That(panneau.IconesDuRappel.Select(i => i.image.enabled), Has.All.True, "pendant le combat, une icône de la rangée repliée est cachée");
            Assert.That(panneau.Fond.enabled, Is.False, "pendant le combat, le fond du panneau reste allumé");
            Assert.That(panneau.Icones, Is.Not.Empty);
            Assert.That(panneau.Icones.Select(i => i.image.enabled), Has.All.False, "pendant le combat, une icône du panneau entier reste allumée");
        }

        // ------------------------------- un fichier refusé

        [TestCase("vague apres 4 : dragon\n", "dragon")]
        [TestCase("vague apres 4 : contact@cave\n", "cave")]
        [TestCase("vague : contact\n", "ne peut jamais partir")]
        [TestCase("# rien\n", "aucune vague")]
        public void UnFichierRefuseNeLanceJamaisLaSalleEtDitPourquoi(string texte, string raison)
        {
            PoserLaSalle(texte);
            LogAssert.Expect(LogType.Error, new Regex("SALLE"));
            Assert.That(salle.Preparer(), Is.False, "une salle fausse est acceptée");
            Assert.That(salle.Refus, Does.Contain(raison), "le refus ne dit pas sa raison");
            controle.Placer(salle.depart.position + Vector3.up);
            Jouer(TEMPS_DE_L_ENTREE, TEMPS_DE_L_ENTREE + 8);
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Attente), "une salle refusée se lance quand même");
            Assert.That(salle.EnnemisVivants, Is.EqualTo(0));
        }

        // ------------------------------- le cercle, les repères, la porte

        [Test]
        public void LeCercleDeDepartSeVoitTantQueLaSalleAttendPuisSEfface()
        {
            PoserLaSalle(TROIS_VAGUES);
            Image(TEMPS_DE_L_ENTREE);
            var cercle = salle.Cercle;
            Assert.That(cercle, Is.Not.Null, "la salle n'a pas de cercle de départ");
            Assert.That(cercle.enabled, Is.True, "le cercle ne se voit pas alors que la salle attend");
            Assert.That(cercle.transform.IsChildOf(salle.depart), Is.True);
            Assert.That(cercle.transform.localPosition.y, Is.EqualTo(reglages.hauteurDuCercle));
            var rayons = cercle.GetComponent<MeshFilter>().sharedMesh.vertices.Select(s => s.magnitude).ToList();
            Assert.That(rayons.Max(), Is.EqualTo(reglages.rayonDuDepart).Within(1e-3f), "le cercle dessiné n'a pas le rayon qui lance la salle");
            Assert.That(rayons.Min(), Is.EqualTo(reglages.rayonDuDepart - reglages.epaisseurDuCercle).Within(1e-3f));
            var danger = AssetDatabase.LoadAssetAtPath<Material>("Assets/Larsen/Rendu/Danger.mat");
            Assert.That(cercle.sharedMaterial, Is.Not.SameAs(danger), "le cercle de départ est de la couleur du danger");

            foreach (var entree in salle.entrees)
            {
                Assert.That(entree.childCount, Is.EqualTo(1), "l'entrée " + entree.name + " n'a pas son repère");
                Assert.That(entree.GetComponentsInChildren<Collider>(true), Is.Empty, "le repère d'une entrée arrête les corps");
            }

            controle.Placer(salle.depart.position + Vector3.up);
            Image(TEMPS_DE_L_ENTREE + 0.5);
            Assert.That(cercle.enabled, Is.False, "le cercle reste alors que la salle est lancée");
            Image(TEMPS_DE_L_ENTREE + 1);
            foreach (var entree in salle.entrees) Assert.That(entree.childCount, Is.EqualTo(1), "un second repère est posé sous " + entree.name);
        }

        [Test]
        public void LaPorteSeFranchitDansSaLargeurAuDelaDeSaFaceExterieure()
        {
            PoserLaSalle(TROIS_VAGUES);
            var ici = porte.transform.position;
            Assert.That(porte.Franchie(ici + Vector3.forward * 2), Is.False, "une porte fermée est franchie");
            porte.Ouvrir();
            Assert.That(porte.Franchie(ici + Vector3.forward * 0.3f), Is.True, "juste au-delà de sa face extérieure, la porte n'est pas franchie");
            Assert.That(porte.Franchie(ici + Vector3.forward * 0.2f), Is.False, "dans l'épaisseur de la porte, elle est déjà franchie");
            Assert.That(porte.Franchie(ici - Vector3.forward * 2), Is.False, "devant la porte, elle est franchie");
            Assert.That(porte.Franchie(ici + Vector3.forward * 2 + Vector3.right * 1.4f), Is.True);
            Assert.That(porte.Franchie(ici + Vector3.forward * 2 + Vector3.right * 1.6f), Is.False, "à côté de la porte, elle est franchie");
        }

        // ------------------------------- le temps de combat

        [Test]
        public void LeTempsDeCombatNeCompteNiLaPauseNiCeQuiLaSuitDeuxFois()
        {
            var combat = new TempsDeCombat();
            Assert.That(combat.Lire(5, false), Is.EqualTo(5));
            Assert.That(combat.Lire(6, true), Is.EqualTo(6), "le temps où la pause commence est perdu");
            Assert.That(combat.Lire(20, true), Is.EqualTo(6), "le temps de combat avance pendant la pause");
            Assert.That(combat.Lire(26, false), Is.EqualTo(6), "la reprise ne retire pas les temps de la pause");
            Assert.That(combat.Suspendus, Is.EqualTo(20));
            Assert.That(combat.Lire(30, false), Is.EqualTo(10));
            Assert.That(combat.Lire(31, true), Is.EqualTo(11));
            Assert.That(combat.Lire(41, false), Is.EqualTo(11));
            Assert.That(combat.Suspendus, Is.EqualTo(30));
        }

        // ------------------------------- la salle du jeu et ses réglages

        [Test]
        public void LesReglagesDeLaSalleSontEntierementRegles()
        {
            var asset = AssetDatabase.LoadAssetAtPath<ReglagesDeLaSalle>(CHEMIN_DES_REGLAGES);
            var champs = typeof(ReglagesDeLaSalle).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
                .Where(f => f.FieldType == typeof(float) || f.FieldType == typeof(int)).ToList();
            Assert.That(champs, Is.Not.Empty, "aucun champ chiffré lu : le contrôle ne prouve rien");
            var nonRegles = champs.Where(f => !(Convert.ToSingle(f.GetValue(asset)) > 0)).Select(f => f.Name).ToList();
            Assert.That(nonRegles, Is.Empty, "champs à 0 ou négatifs, donc non réglés : " + string.Join(", ", nonRegles));
        }

        // Les trois ennemis que la salle du jeu mêle : ceux de l'arène, pas ceux des Orgues.
        static readonly string[] TYPES_DE_LA_SALLE_DU_JEU = { "contact", "tireur", "lourd" };

        // La salle du jeu se lit avec les types du catalogue et les quatre entrées : trois ou quatre vagues, qui mêlent les
        // trois ennemis de l'arène, et dont chacune après la première entre avant que la précédente soit finie.
        [Test]
        public void LaSalleDuJeuEstAccepteeEtMeleLesTroisEnnemis()
        {
            var fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(CHEMIN_DE_LA_SALLE_DU_JEU);
            Assert.That(fichier, Is.Not.Null, "la salle du jeu n'est pas à " + CHEMIN_DE_LA_SALLE_DU_JEU);
            var donnees = Salle.Lire(fichier.text, TroisEnnemisTests.CatalogueLivre().Noms(), ENTREES);
            Assert.That(donnees.Vagues.Count, Is.InRange(3, 4), "la salle du jeu n'a pas trois ou quatre vagues");
            var types = donnees.Vagues.SelectMany(v => v.Ennemis).Select(e => e.Type).Distinct().ToList();
            Assert.That(types, Is.EquivalentTo(TYPES_DE_LA_SALLE_DU_JEU), "la salle du jeu ne mêle pas les trois ennemis de l'arène");
            Assert.That(donnees.Vagues[0].TempsApres, Is.GreaterThan(0), "la première vague entre à l'ouverture, sans laisser un temps au joueur");
            for (int i = 1; i < donnees.Vagues.Count; i++)
            {
                Assert.That(donnees.Vagues[i].EnnemisRestants, Is.GreaterThanOrEqualTo(1), "la vague " + (i + 1) + " attend que la précédente soit finie : un temps mort");
                Assert.That(donnees.Vagues[i].TempsApres, Is.GreaterThan(0), "la vague " + (i + 1) + " ne part jamais seule");
            }
            Assert.That(donnees.Vagues.SelectMany(v => v.Ennemis).All(e => e.Entree != null), Is.True, "un ennemi de la salle du jeu ne nomme pas son entrée");
        }
    }
}
