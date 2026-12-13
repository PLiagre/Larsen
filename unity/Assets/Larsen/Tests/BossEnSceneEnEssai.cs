using System;
using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // L'arène du boss montée loin de l'arène : un vrai héros à grande vie, son morceau sur une horloge audio qui avance par
    // tampons entiers (ou qui se pose à l'échantillon près), son combo et ce qu'il porte, la salle et son cercle de départ, la
    // run du jeu reliée au boss (ou le fichier complet, à deux lieux, pour un test du code gelé), et le boss relié au catalogue livré, au fichier de boss du jeu et au morceau du boss, et au
    // sonneur pour les Orgues (son fichier, une copie de son morceau, son type). Une image joue,
    // dans l'ordre du jeu : le morceau, le héros, le combo, la salle, la run, puis le boss.
    public abstract class BossEnSceneEnEssai
    {
        public const string CHEMIN_DU_FICHIER_DU_BOSS = TroisEnnemisTests.CHEMIN_DU_FICHIER_DU_BOSS;
        protected static readonly Vector3 AILLEURS = new Vector3(900, 0, -900);
        // Les durées des images, en secondes, jouées en boucle : de 7 à 33 ms, irrégulières.
        protected static readonly double[] IMAGES_S = { 0.0167, 0.007, 0.033, 0.011, 0.025, 0.0167, 0.009, 0.031, 0.014, 0.02, 0.0083 };
        // Le pas des images posées à l'échantillon près : 4 ms.
        protected const double PAS_PRECIS_S = 0.004;
        // Une vie que les coups du boss ne vident pas pendant un test : le héros reste debout.
        protected const int VIE_DU_HEROS = 1000000;
        // Des points qui vident n'importe quelle part d'un seul coup.
        protected const float COUP_QUI_VIDE = 100000;
        // La place où le héros attend le boss, devant le cercle, au sud de l'arrivée.
        protected static readonly Vector3 PLACE_DU_HEROS = new Vector3(0, 1, 0);
        // Les entrées de la salle, aux coins de l'arène, comme dans la scène.
        static readonly string[] ENTREES = { "nord-est", "nord-ouest", "sud-est", "sud-ouest" };
        static readonly Vector3[] COINS = { new Vector3(7, 0, 7), new Vector3(-7, 0, 7), new Vector3(7, 0, -7), new Vector3(-7, 0, -7) };

        // Une horloge audio qui avance par tampons entiers de mixage, comme la sortie du jeu, ou qui se pose où le test veut.
        protected sealed class SourceEnTampons : ISourceAudio, ITamponDeMixage
        {
            double origine;
            long mixes;
            double ecoule;

            public int Frequence { get; }
            public int Tampon { get; }
            public double TempsDsp => origine + (double)mixes / Frequence;

            public SourceEnTampons(int frequence, int tampon, double origine)
            {
                Frequence = frequence;
                Tampon = tampon;
                this.origine = origine;
            }

            // Fait passer `secondes` : l'horloge audio avance des tampons entiers qu'elles contiennent.
            public void Avancer(double secondes)
            {
                ecoule += secondes;
                long voulus = (long)Math.Floor(ecoule * Frequence);
                while (mixes + Tampon <= voulus) mixes += Tampon;
            }

            // Pose l'horloge audio à `tempsDsp`, d'où elle avancera ensuite.
            public void Poser(double tempsDsp)
            {
                origine = tempsDsp;
                mixes = 0;
                ecoule = 0;
            }
        }

        protected sealed class SortieMuette : ISortieDuMorceau
        {
            public long Position => 0;
            public bool Joue => false;
            public void Programmer(AudioClip clip, double depart) { }
            public void Arreter() { }
        }

        protected ReglagesDuHeros reglages;
        protected ReglagesDuTemps temps;
        protected ReglagesDesCouches couches;
        protected ReglagesDeLaSalle reglagesDeLaSalle;
        protected ReglagesDuMorceauEnSections morceauDuBoss;
        protected ReglagesDuMorceauEnSections morceauDuSonneur;
        protected ControleDuHeros controle;
        protected HorlogeDuMorceau horloge;
        protected EquipementDuHeros equipement;
        protected ComboDuHeros combo;
        protected ControleDeLaSalle salle;
        protected ControleDeLaRun run;
        protected ControleDuBoss boss;
        protected SourceEnTampons source;
        protected int images;
        protected readonly List<Object> aDetruire = new List<Object>();

        protected int Frequence => source.Frequence;
        protected CombatDuBoss Combat => boss.Combat;
        protected PlanDuBoss Plan => boss.Plan;
        protected long Echantillons => horloge.EchantillonsJoues;
        protected double Instant => horloge.Horloge.Instant(horloge.EchantillonsJoues);
        protected long Temps => horloge.Horloge.TempsEnCours(horloge.EchantillonsJoues);
        protected double PlusGrandeImage => IMAGES_S.Max();
        // Le fichier de run que la run d'essai lit : celui du jeu, ou le fichier complet pour un test du code gelé.
        protected virtual string CheminDuFichierDeRun => RunEnSceneEnEssai.CHEMIN_DE_LA_RUN;

        protected void Monter(int frequence = 48000, int tampon = 256)
        {
            reglages = HerosTests.ReglageLivre();
            reglages.pointsDeVie = VIE_DU_HEROS;
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            couches = CouchesEnSceneTests.CouchesLivrees();
            reglagesDeLaSalle = SalleEnSceneTests.ReglagesLivres();
            morceauDuBoss = SectionsEnSceneTests.BossLivre();
            morceauDuSonneur = MorceauDuSonneurTests.SonneurLivre();
            aDetruire.AddRange(new Object[] { reglages, temps, couches, reglagesDeLaSalle, morceauDuBoss, morceauDuSonneur });

            controle = Poser(new GameObject("Héros d'essai")).AddComponent<ControleDuHeros>();
            controle.reglages = reglages;
            controle.Placer(AILLEURS + PLACE_DU_HEROS);

            horloge = Poser(new GameObject("Morceau d'essai", typeof(AudioSource))).AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.couches = couches;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            horloge.FabriqueDesSorties = (c, audio) => new SortieMuette();
            source = new SourceEnTampons(frequence, tampon, 10);
            Assert.That(horloge.Demarrer(source), Is.True);
            controle.horloge = horloge;

            equipement = Poser(new GameObject("Équipement d'essai")).AddComponent<EquipementDuHeros>();
            equipement.fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            Assert.That(equipement.Preparer(), Is.True, "le fichier d'objets du jeu est refusé : " + equipement.Refus);

            combo = Poser(new GameObject("Combo d'essai")).AddComponent<ComboDuHeros>();
            combo.heros = controle;
            combo.horloge = horloge;
            combo.reglages = couches;
            combo.Brancher();

            var objet = Poser(new GameObject("Salle d'essai"));
            objet.transform.position = AILLEURS;
            salle = objet.AddComponent<ControleDeLaSalle>();
            salle.reglages = reglagesDeLaSalle;
            salle.fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(SalleEnSceneTests.CHEMIN_DE_LA_SALLE_DU_JEU);
            salle.catalogue = TroisEnnemisTests.CatalogueLivre();
            salle.heros = controle;
            salle.horloge = horloge;
            salle.matiereDuCercle = AssetDatabase.LoadAssetAtPath<Material>("Assets/Larsen/Rendu/Anneau.mat");
            salle.matiereDesEntrees = AssetDatabase.LoadAssetAtPath<Material>("Assets/Larsen/Rendu/Repere.mat");
            salle.depart = Enfant(objet.transform, "Départ", new Vector3(3.5f, 0, -3.5f));
            salle.entrees = ENTREES.Select((nom, i) => Enfant(objet.transform, nom, COINS[i])).ToArray();
            salle.Sortir = () => { };

            run = Poser(new GameObject("Run d'essai")).AddComponent<ControleDeLaRun>();
            run.fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(CheminDuFichierDeRun);
            Assert.That(run.fichier, Is.Not.Null, "le fichier de run n'est pas à " + CheminDuFichierDeRun);
            run.salles = RunEnSceneEnEssai.SallesLivrees();
            run.lieux = RunEnSceneEnEssai.LieuxLivres();
            run.salle = salle;
            run.heros = controle;
            run.horloge = horloge;
            run.equipement = equipement;
            run.Brancher();
            combo.run = run;

            boss = Poser(new GameObject("Boss d'essai")).AddComponent<ControleDuBoss>();
            boss.catalogue = TroisEnnemisTests.CatalogueLivre();
            boss.fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(CHEMIN_DU_FICHIER_DU_BOSS);
            boss.morceau = morceauDuBoss;
            boss.autresBoss = RunEnSceneEnEssai.AutresBossLivres(morceauDuSonneur);
            boss.heros = controle;
            boss.horloge = horloge;
            boss.salle = salle;
            boss.run = run;
            boss.cercle = Enfant(objet.transform, "Cercle du boss", new Vector3(-3.5f, 0, -3.5f));
            boss.arrivee = Enfant(objet.transform, "Arrivée du boss", new Vector3(0, 0, 6.5f));
            Assert.That(boss.Preparer(), Is.True, "le boss ne se prépare pas : " + boss.Refus);
            // La run du jeu nomme le boss : elle n'est acceptée qu'avec lui.
            run.boss = boss;
            run.Brancher();
            Assert.That(run.Plan, Is.Not.Null, "le fichier de run du jeu est refusé avec le boss du jeu : " + run.Refus);

            Physics.SyncTransforms();
            // Le morceau des salles a commencé : le cercle peut lancer le boss.
            JouerPendant(temps.delaiDuDepart + 0.5);
        }

        [TearDown]
        public virtual void Ranger()
        {
            foreach (var objet in aDetruire)
                if (objet != null) Object.DestroyImmediate(objet);
            aDetruire.Clear();
        }

        protected GameObject Poser(GameObject objet)
        {
            aDetruire.Add(objet);
            return objet;
        }

        static Transform Enfant(Transform parent, string nom, Vector3 ou)
        {
            var enfant = new GameObject(nom).transform;
            enfant.SetParent(parent, false);
            enfant.localPosition = ou;
            return enfant;
        }

        // Une image du jeu de `dt` secondes : l'horloge audio avance de ses tampons, puis chacun joue dans l'ordre du jeu.
        protected void Image(double dt)
        {
            source.Avancer(dt);
            Jouer((float)dt);
        }

        // Une image posée à `echantillons` du morceau en cours, à l'échantillon près, `dt` secondes après la précédente ;
        // `avant` se fait l'horloge posée, avant que quiconque joue : un geste du joueur pressé à cet échantillon.
        protected void ImagePosee(long echantillons, double dt, Action avant = null)
        {
            source.Poser(horloge.Depart + (double)echantillons / Frequence);
            avant?.Invoke();
            Jouer((float)dt);
        }

        // Le premier échantillon du morceau en cours qui atteint le temps `temps`.
        protected long PremierEchantillonDuTemps(long temps)
        {
            long e = (long)Math.Ceiling(horloge.Horloge.Carte.InstantDuTemps(temps) * Frequence);
            while (e > 0 && horloge.Horloge.TempsEnCours(e - 1) >= temps) e--;
            while (horloge.Horloge.TempsEnCours(e) < temps) e++;
            return e;
        }

        // La zone de l'attaque `nom` posée par le boss, quand elle existe.
        protected ZoneDuBoss Zone(string nom) => boss.Zones.FirstOrDefault(z => z.Nom == nom);

        void Jouer(float dt)
        {
            images++;
            horloge.Actualiser();
            controle.Avancer(dt);
            combo.Actualiser();
            salle.Actualiser();
            run.Actualiser();
            boss.Actualiser(dt);
        }

        // La durée de l'image suivante, dans la boucle des durées irrégulières.
        protected double ProchaineImage => IMAGES_S[images % IMAGES_S.Length];

        protected void JouerPendant(double secondes)
        {
            for (double joue = 0; joue < secondes;)
            {
                double dt = ProchaineImage;
                Image(dt);
                joue += dt;
            }
        }

        // Joue des images jusqu'à ce que `condition` soit vraie ; au-delà de `secondes`, le test échoue avec `pourquoi`.
        protected void JouerJusqua(Func<bool> condition, double secondes, string pourquoi)
        {
            for (double joue = 0; !condition(); )
            {
                Assert.That(joue, Is.LessThan(secondes), pourquoi);
                double dt = ProchaineImage;
                Image(dt);
                joue += dt;
            }
        }

        // Le héros entre dans le cercle du boss, puis revient à sa place : le boss est engagé.
        protected void Entrer()
        {
            controle.Placer(boss.cercle.position + Vector3.up);
            Physics.SyncTransforms();
            Image(ProchaineImage);
            Assert.That(boss.Engage, Is.True, "le héros dans le cercle du boss ne l'engage pas");
            controle.Placer(AILLEURS + PLACE_DU_HEROS);
            Physics.SyncTransforms();
        }

        // Fait monter l'intensité de cibles touchées, au temps lu, jusqu'au seuil de la couche `couche` (0 pour la première).
        protected void MonterLIntensiteJusquALaCouche(int couche)
        {
            int seuil = combo.Intensite.Regles.Seuils[couche];
            for (int k = 0; k < couches.intensiteMaximale && combo.Intensite.Valeur < seuil; k++) combo.Signaler(EvenementDuCombat.CibleTouchee);
            Assert.That(combo.Intensite.Valeur, Is.GreaterThanOrEqualTo(seuil), "l'intensité n'atteint pas le seuil de la couche " + (couche + 1) + " : le test ne prouve rien");
        }

        // Le cœur est entré dans sa première phase : le morceau du boss a commencé et une image l'a lu.
        protected void AttendreLaPremierePhase() =>
            JouerJusqua(() => Combat != null && Combat.Phase >= 0, 5, "le boss n'entre pas dans sa première phase");

        // Un coup du héros qui vide la part entendue.
        protected void ViderLaPart() => boss.Corps.Encaisser(reglages, COUP_QUI_VIDE, true);

        // Vide la part de la phase en cours et joue jusqu'à l'entrée de la suivante.
        protected void PasserALaPhaseSuivante()
        {
            int phase = Combat.Phase;
            ViderLaPart();
            Assert.That(Combat.Chancelle, Is.True, "la part vidée ne fait pas chanceler le boss");
            JouerJusqua(() => Combat.Phase == phase + 1, 10, "la phase " + (phase + 1) + " n'arrive pas");
        }

        // Le premier temps de la mesure où chaque phase est entrée, lu dans le récit du cœur : le temps 0 de son cycle.
        protected Dictionary<int, long> DebutsDesPhases() => Combat.Recit.Evenements
            .Where(e => e.Sorte == SorteDEvenementDuBoss.PhaseEntree)
            .ToDictionary(e => e.Phase, e => e.DebutDeLaMesure);

        protected List<long> Frappes() => Combat.Recit.Evenements.Where(e => e.Sorte == SorteDEvenementDuBoss.CoupFrappe).Select(e => e.Temps).ToList();
    }
}
