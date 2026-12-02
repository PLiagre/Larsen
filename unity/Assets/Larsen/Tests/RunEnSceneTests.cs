using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // La run en scène, loin de l'arène : un vrai héros, son morceau sur une horloge audio posée par le test, son combo et
    // ce qu'il porte, une salle à deux portes, le butin du seuil, la relance et la run, reliée au fichier de run du jeu et
    // aux douze salles livrées. Les ennemis sont abattus par le test, chacun à l'image qui suit son entrée.
    //   - Le fichier de run du jeu reprend les chiffres du fichier d'essai du cœur et nomme les douze salles livrées.
    //   - Une run jouée traverse les douze salles et les deux haltes dans l'ordre que le cœur tire pour la graine lue à
    //     l'entrée dans le cercle, chaque salle jouant son fichier, puis finit. Une run du cœur, menée à côté sur la même
    //     graine avec les mêmes choix, en donne la référence : mêmes salles, mêmes portes, même objet, même bourse, même
    //     récit. Les deux portes promettent deux récompenses différentes, et la salle nettoyée donne ce que promettait la
    //     porte prise : l'objet de l'emplacement, ou le cuivre en plus, à l'image du nettoyage.
    //   - La porte franchie garde la vie, l'ultime, le combo, l'équipement et la bourse, et ouvre la salle suivante sur le
    //     temps qui suit, sans cercle. La mort ramène à la première salle en attente, cases et bourse vides, et la run
    //     suivante part sur une graine neuve.
    //   - Un fichier de run sans salle, ou qui nomme une salle qu'aucun fichier ne porte, est refusé : la run ne part pas.
    //   - Le bandeau relié à la run dit son rang et son état de l'attente à la halte, et le panneau des commandes ne laisse
    //     que le rappel une fois la run partie.
    //   - Le compteur de la bourse, relié à la run, aux cases et au morceau, dit « 0 cuivre » avant le départ, le cuivre de
    //     la bourse à l'image où la salle est nettoyée (une note sonne à chaque gain, pas aux images suivantes), et
    //     « 0 cuivre » après la mort. Il est à droite des cases, à leur hauteur, sans les toucher ; sa toile ne reçoit
    //     aucune entrée et passe sous la pause et l'écran de mort.
    //   - La durée de la run est celle de l'horloge audio, pauses retirées, au temps près, et s'arrête à la fin.
    public class RunEnSceneTests : InputTestFixture
    {
        public const string CHEMIN_DE_LA_RUN = "Assets/Larsen/Run/RunDuJeu.txt";
        public const string DOSSIER_DES_SALLES = "Assets/Larsen/Salles/Run";
        public const string CHEMIN_DES_REGLAGES_DE_LA_RUN = "Assets/Larsen/Run/ReglagesDeLaRun.asset";
        static readonly Vector3 AILLEURS = new Vector3(-900, 0, 900);
        static readonly string[] ENTREES = { "nord-est", "nord-ouest", "sud-est", "sud-ouest" };
        const int FREQUENCE = 48000;
        // Le temps du morceau au milieu duquel le héros entre dans le cercle : la première salle s'ouvre au temps suivant.
        const int TEMPS_DE_L_ENTREE = 8;
        // Une image tous les quarts de temps.
        const double PAS = 0.25;
        // Le plus de temps qu'une salle peut durer avant que le test la dise bloquée : ses vagues partent au plus tard au
        // temps 64 après son ouverture.
        const int TEMPS_MAX_PAR_SALLE = 200;
        // Les temps qu'une pause dure, et ceux qu'on reste dans une halte.
        const int TEMPS_DE_PAUSE = 40;
        const int TEMPS_A_LA_HALTE = 2;
        // Les gestes justes qui font monter le combo et charger l'ultime avant de passer une porte.
        const int GESTES = 3;
        const string HALTE = "halte";
        static readonly string[] NOMS_DES_SALLES = Enumerable.Range(1, 3).SelectMany(s => Enumerable.Range(1, 4).Select(r => "serie-" + s + "-salle-" + r)).ToArray();

        sealed class SourceAudioPosee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        // Une source qui ne joue rien : l'horloge ne se recale pas sur elle.
        sealed class SortieMuette : ISortieDuMorceau
        {
            public long Position => 0;
            public bool Joue => false;
            public void Programmer(AudioClip clip, double depart) { }
            public void Arreter() { }
        }

        ReglagesDuHeros reglages;
        ReglagesDuTemps temps;
        ReglagesDesCouches couches;
        ReglagesDeLaSalle reglagesDeLaSalle;
        ReglagesDuButin reglagesDuButin;
        ReglagesDeLaRun reglagesDeLaRun;
        ControleDuHeros controle;
        HorlogeDuMorceau horloge;
        ComboDuHeros combo;
        EquipementDuHeros equipement;
        ControleDeLaSalle salle;
        Porte porte;
        Porte secondePorte;
        ButinDuSeuil seuil;
        EmplacementsDuHeros cases;
        BourseDuHeros bourse;
        Relance relance;
        ControleDeLaRun run;
        SourceAudioPosee source;
        double atteint;
        readonly List<Object> aDetruire = new List<Object>();

        double DureeDUnTemps => 60.0 / temps.tempo;
        Butin Butin => equipement.Butin;

        // Les douze fichiers de salle livrés, dans l'ordre de leur nom.
        public static TextAsset[] SallesLivrees()
        {
            var dossier = Path.Combine(Application.dataPath, "Larsen", "Salles", "Run");
            Assert.That(Directory.Exists(dossier), Is.True, "le dossier des salles de la run est introuvable : " + dossier);
            return Directory.GetFiles(dossier, "*.txt").OrderBy(f => f, StringComparer.Ordinal)
                .Select(f => AssetDatabase.LoadAssetAtPath<TextAsset>(DOSSIER_DES_SALLES + "/" + Path.GetFileName(f))).ToArray();
        }

        public override void Setup()
        {
            base.Setup();
            reglages = HerosTests.ReglageLivre();
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            couches = CouchesEnSceneTests.CouchesLivrees();
            reglagesDeLaSalle = SalleEnSceneTests.ReglagesLivres();
            aDetruire.AddRange(new Object[] { reglages, temps, couches, reglagesDeLaSalle });
            reglagesDuButin = AssetDatabase.LoadAssetAtPath<ReglagesDuButin>(ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
            Assert.That(reglagesDuButin, Is.Not.Null);
            reglagesDeLaRun = AssetDatabase.LoadAssetAtPath<ReglagesDeLaRun>(CHEMIN_DES_REGLAGES_DE_LA_RUN);
            Assert.That(reglagesDeLaRun, Is.Not.Null, "les réglages de la run ne sont pas à " + CHEMIN_DES_REGLAGES_DE_LA_RUN);

            controle = Poser(new GameObject("Héros d'essai")).AddComponent<ControleDuHeros>();
            controle.reglages = reglages;
            controle.Placer(AILLEURS + Vector3.up);

            horloge = Poser(new GameObject("Morceau d'essai", typeof(AudioSource))).AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.couches = couches;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            horloge.FabriqueDesSorties = (c, audio) => new SortieMuette();
            source = new SourceAudioPosee { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True);
            controle.horloge = horloge;

            equipement = Poser(new GameObject("Équipement d'essai")).AddComponent<EquipementDuHeros>();
            equipement.fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            Assert.That(equipement.Preparer(), Is.True, "le fichier d'objets du jeu est refusé : " + equipement.Refus);

            combo = Poser(new GameObject("Combo d'essai")).AddComponent<ComboDuHeros>();
            combo.heros = controle;
            combo.horloge = horloge;
            combo.reglages = couches;
            combo.equipement = equipement;
            combo.Brancher();

            PoserLaSalle();

            seuil = Poser(new GameObject("Seuil d'essai")).AddComponent<ButinDuSeuil>();
            seuil.reglages = reglagesDuButin;
            seuil.equipement = equipement;
            seuil.salle = salle;
            seuil.heros = controle;
            seuil.horloge = horloge;
            seuil.matiere = salle.matiereDuCercle;
            salle.seuil = seuil;

            run = Poser(new GameObject("Run d'essai")).AddComponent<ControleDeLaRun>();
            run.fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(CHEMIN_DE_LA_RUN);
            Assert.That(run.fichier, Is.Not.Null, "le fichier de run du jeu n'est pas à " + CHEMIN_DE_LA_RUN);
            run.salles = SallesLivrees();
            run.salle = salle;
            run.heros = controle;
            run.horloge = horloge;
            run.equipement = equipement;
            run.seuil = seuil;
            run.reglages = reglagesDeLaRun;
            run.Brancher();

            cases = Poser(new GameObject("Cases d'essai")).AddComponent<EmplacementsDuHeros>();
            cases.equipement = equipement;
            cases.reglages = reglagesDuButin;
            cases.combo = combo;

            bourse = Poser(new GameObject("Bourse d'essai")).AddComponent<BourseDuHeros>();
            bourse.reglages = reglagesDeLaRun;
            bourse.run = run;
            bourse.cases = cases;
            bourse.horloge = horloge;
            bourse.Brancher();

            relance = Poser(new GameObject("Relance d'essai")).AddComponent<Relance>();
            relance.heros = controle;
            relance.salle = salle;
            relance.combo = combo;
            relance.equipement = equipement;
            relance.seuil = seuil;
            relance.run = run;
            relance.Brancher();

            Physics.SyncTransforms();
            Image(TEMPS_DE_L_ENTREE - 1);
        }

        public override void TearDown()
        {
            foreach (var objet in aDetruire)
                if (objet != null) Object.DestroyImmediate(objet);
            aDetruire.Clear();
            base.TearDown();
        }

        GameObject Poser(GameObject objet)
        {
            aDetruire.Add(objet);
            return objet;
        }

        // La salle d'essai : son cercle de départ à l'écart du héros, quatre entrées aux coins, deux portes au nord, de part
        // et d'autre du milieu.
        void PoserLaSalle()
        {
            var objet = Poser(new GameObject("Salle d'essai"));
            objet.transform.position = AILLEURS;
            salle = objet.AddComponent<ControleDeLaSalle>();
            salle.reglages = reglagesDeLaSalle;
            salle.fichier = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Larsen/Salles/SalleDuJeu.txt");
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

            porte = PoserUnePorte("Porte d'essai", -2.5f);
            secondePorte = PoserUnePorte("Seconde porte d'essai", 2.5f);
            salle.porte = porte;
            salle.secondePorte = secondePorte;
        }

        Porte PoserUnePorte(string nom, float x)
        {
            var battant = Poser(GameObject.CreatePrimitive(PrimitiveType.Cube));
            battant.name = nom;
            battant.transform.position = AILLEURS + new Vector3(x, 0.5f, 10);
            battant.transform.localScale = new Vector3(3, 1, 0.5f);
            return battant.AddComponent<Porte>();
        }

        // Pose l'horloge audio au temps `t` du morceau, puis joue une image : le combo, la salle, la run.
        void Image(double t)
        {
            atteint = t;
            source.TempsDsp = horloge.Depart + t * DureeDUnTemps;
            combo.Actualiser();
            salle.Actualiser();
            run.Actualiser();
            cases.Actualiser();
            bourse.Actualiser();
        }

        // Joue une image tous les quarts de temps, du temps `de` au temps `a`.
        void Jouer(double de, double a)
        {
            for (double t = de; t <= a; t += PAS) Image(t);
        }

        // Le héros entre dans le cercle au milieu du temps `temps` : la run part, et sa première salle s'ouvre au temps suivant.
        void EntrerDansLeCercle(double temps)
        {
            controle.Placer(salle.depart.position + Vector3.up);
            Physics.SyncTransforms();
            Image(temps + 0.5);
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat), "le héros dans le cercle ne lance pas la première salle");
        }

        void Abattre(ControleDeLEnnemi ennemi) => ennemi.Encaisser(reglages, ennemi.reglages.pointsDeVie);

        // Joue la salle en cours image par image, chaque ennemi abattu à l'image qui suit son entrée, jusqu'à l'image qui
        // la nettoie. Rend les ennemis abattus et le cuivre que la bourse a gagné à cette image ; avant elle, la bourse ne
        // bouge pas.
        (int abattus, int gain) Nettoyer()
        {
            int abattus = 0;
            double fin = atteint + TEMPS_MAX_PAR_SALLE;
            while (true)
            {
                Assert.That(atteint, Is.LessThan(fin), "la salle " + salle.fichier.name + " ne se nettoie pas");
                foreach (var ennemi in salle.Ennemis.ToList())
                {
                    Abattre(ennemi);
                    abattus++;
                }
                int avant = run.Cuivre;
                int notes = bourse.NotesJouees;
                Assert.That(seuil.Pose, Is.False, "un objet est posé avant que la salle soit nettoyée");
                Image(atteint + PAS);
                if (salle.Etat == EtatDeLaSalle.Nettoyee) return (abattus, run.Cuivre - avant);
                Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat));
                Assert.That(run.Cuivre, Is.EqualTo(avant), "la bourse gagne avant que la salle soit nettoyée");
                Assert.That(bourse.NotesJouees, Is.EqualTo(notes), "une note sonne avant que la salle soit nettoyée");
                Assert.That(bourse.Ecrit, Is.EqualTo(avant + " cuivre"), "le compteur bouge avant que la salle soit nettoyée");
            }
        }

        // Le héros va sur le seuil et équipe l'objet posé.
        void EquiperAuSeuil()
        {
            controle.Placer(seuil.Seuil + Vector3.up);
            Physics.SyncTransforms();
            Assert.That(seuil.Equiper(), Is.True, "le héros sur le seuil n'équipe pas l'objet");
        }

        // Le héros passe la porte `indice` (0 la première, 1 la seconde), à l'image suivante.
        void Franchir(int indice)
        {
            var cible = indice == 0 ? porte : secondePorte;
            Assert.That(cible.Ouverte, Is.True, "la porte " + indice + " est fermée : le héros ne peut pas la passer");
            controle.Placer(cible.transform.position + Vector3.forward * 1.5f);
            Physics.SyncTransforms();
            Image(atteint + PAS);
        }

        // `n` parades pressées chacune pile sur un temps, à partir du temps `premier` : le héros ne quitte pas sa place.
        void GestesJustes(int n, long premier)
        {
            for (int i = 0; i < n; i++)
            {
                Image(premier + i);
                Assert.That(controle.Commander(ActionDuHeros.Parade), Is.True, "la parade ne part pas");
                for (int pas = 0; pas < 2000 && controle.Automate.Etat != EtatDuHeros.Libre; pas++) controle.Avancer(0.01f);
                Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre), "le héros ne redevient pas libre");
            }
        }

        // Le temps de combat sur lequel la salle lancée à l'image `t` doit s'ouvrir : celui qui suit le temps de `t`.
        long OuvertureApres(double t) => (long)Math.Floor(t) + 1 - salle.TempsSuspendus;

        // Les ennemis que le cœur lit dans le fichier de la salle `nom`.
        int EnnemisDuFichier(string nom)
        {
            var fichier = run.salles.First(f => f.name == nom);
            return Salle.Lire(fichier.text).Vagues.Sum(v => v.Ennemis.Count());
        }

        // Les portes de la salle : celles que la run propose, ouvertes une à une, et deux portes ne promettent jamais la
        // même chose.
        void LesPortesSontCellesDe(Run reference, string ou)
        {
            Assert.That(run.Run.Portes.Select(p => p.ToString()), Is.EqualTo(reference.Portes.Select(p => p.ToString())), "les portes ne sont pas celles du cœur, " + ou);
            Assert.That(porte.Ouverte, Is.EqualTo(reference.Portes.Count >= 1), "la première porte, " + ou);
            Assert.That(secondePorte.Ouverte, Is.EqualTo(reference.Portes.Count >= 2), "la seconde porte ne suit pas le nombre de portes proposées, " + ou);
            // Une transformée sans enfant se compare à une autre comme une collection vide : on cherche celle-là, et pas une autre.
            Assert.That(salle.PointsAReperer.Contains(porte.transform), Is.True, "la porte ouverte n'est pas repérée au bord de l'écran, " + ou);
            Assert.That(salle.PointsAReperer.Contains(secondePorte.transform), Is.EqualTo(reference.Portes.Count >= 2), "la seconde porte n'est pas repérée quand elle est ouverte, " + ou);
            if (reference.Portes.Count == 2)
                Assert.That(reference.Portes[0].ToString(), Is.Not.EqualTo(reference.Portes[1].ToString()), "deux portes promettent la même récompense, " + ou);
        }

        // La porte que le test prend : tour à tour celle du cuivre et celle d'un objet, quand la run les propose ; sinon la
        // dernière, pour passer aussi par la seconde porte.
        static int Choisir(IReadOnlyList<PorteDeRun> portes, int choix)
        {
            var voulue = choix % 2 == 0 ? NatureDeRecompense.Cuivre : NatureDeRecompense.Objet;
            for (int i = 0; i < portes.Count; i++)
                if (portes[i].Recompense.HasValue && portes[i].Recompense.Value.Nature == voulue) return i;
            return portes.Count - 1;
        }

        // ------------------------------- le fichier du jeu

        // Le fichier de run du jeu est accepté avec les douze salles livrées, en joue trois séries de quatre (douze salles,
        // deux haltes), nomme chaque salle livrée une fois, chacune dans sa série, et reprend les chiffres du fichier
        // d'essai du cœur : les salles jouées par série, les gains et les prix.
        [Test]
        public void LeFichierDeRunDuJeuReprendLesChiffresDEssaiEtNommeLesDouzeSalles()
        {
            Assert.That(run.salles.Select(f => f.name), Is.EqualTo(NOMS_DES_SALLES), "les salles livrées ne sont pas les douze attendues");
            var jeu = run.Plan;
            Assert.That(jeu, Is.Not.Null, "le fichier de run du jeu est refusé : " + run.Refus);
            var essai = PlanDeRun.LireFichier(Path.Combine(Application.dataPath, "..", "..", "coeur", "runs", "essai.txt"));

            Assert.That(jeu.Series.Count, Is.EqualTo(essai.Series.Count).And.EqualTo(3));
            for (int s = 0; s < jeu.Series.Count; s++)
            {
                Assert.That(jeu.Series[s].SallesJouees, Is.EqualTo(essai.Series[s].SallesJouees), "la série " + (s + 1) + " ne joue pas autant de salles que l'essai");
                Assert.That(jeu.Series[s].Salles, Has.All.StartsWith("serie-" + (s + 1) + "-"), "la série " + (s + 1) + " nomme une salle d'une autre série");
            }
            Assert.That(jeu.NombreDeSalles, Is.EqualTo(12));
            Assert.That(jeu.Haltes, Is.EqualTo(2));
            Assert.That(jeu.Series.SelectMany(s => s.Salles), Is.EquivalentTo(NOMS_DES_SALLES), "le fichier de run ne nomme pas chaque salle livrée une fois");
            Assert.That(jeu.GainParSalle, Is.EqualTo(essai.GainParSalle));
            Assert.That(jeu.GainDuCuivre, Is.EqualTo(essai.GainDuCuivre));
            foreach (Rarete rarete in Enum.GetValues(typeof(Rarete)))
                Assert.That(jeu.Prix(rarete), Is.EqualTo(essai.Prix(rarete)), "le prix " + Butin.Nom(rarete) + " n'est pas celui de l'essai");
        }

        // Un fichier sans série, ou qui nomme une salle qu'aucun fichier ne porte, est refusé et dit au journal : le héros
        // dans le cercle ne lance rien, et rien n'entre.
        [TestCase("gain salle 10\ngain cuivre 30\nprix commun 20\nprix rare 45\nprix legendaire 90\n", TestName = "UnFichierDeRunSansSalleEstRefuse")]
        [TestCase("serie 1 : salle-sans-fichier\ngain salle 10\ngain cuivre 30\nprix commun 20\nprix rare 45\nprix legendaire 90\n", TestName = "UneSalleQuAucunFichierNePorteEstRefusee")]
        public void UnFichierDeRunRefuseNeLancePasLaRun(string texte)
        {
            var faux = new TextAsset(texte);
            aDetruire.Add(faux);
            run.fichier = faux;
            LogAssert.Expect(LogType.Error, new Regex("^RUN : "));
            controle.Placer(salle.depart.position + Vector3.up);
            Physics.SyncTransforms();
            Jouer(TEMPS_DE_L_ENTREE + 0.5, TEMPS_DE_L_ENTREE + 20);
            Assert.That(run.Refus, Is.Not.Null.And.Not.Empty, "le fichier faux n'est pas refusé");
            Assert.That(run.Plan, Is.Null);
            Assert.That(run.Partie, Is.False, "une run part d'un fichier refusé");
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Attente), "la salle s'ouvre sur une run refusée");
            Assert.That(salle.EnnemisVivants, Is.EqualTo(0));
        }

        // ------------------------------- la run entière

        // Rouge d'abord : la run jouée traverse ses douze salles et ses deux haltes dans l'ordre que le cœur tire pour la
        // graine lue à l'entrée dans le cercle, chaque salle jouant les ennemis de son fichier, et finit. Chaque salle
        // nettoyée donne ce que promettait la porte prise, ses portes sont celles du cœur, et le récit est le sien.
        [Test]
        public void LaRunDuJeuTraverseSesDouzeSallesEtSesDeuxHaltesDansLOrdreDuCoeurPuisFinit()
        {
            Assert.That(run.Plan, Is.Not.Null, "le fichier de run du jeu est refusé : " + run.Refus);
            Assert.That(run.Partie, Is.False, "la run part avant que le héros entre dans le cercle");
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            double entree = atteint;
            ulong graine = (ulong)horloge.EchantillonsJoues;
            Assert.That(run.Partie, Is.True);
            Assert.That(run.Run.Graine, Is.EqualTo(graine), "la graine n'est pas le nombre d'échantillons joués à l'entrée dans le cercle");
            Assert.That(salle.TempsDOuverture, Is.EqualTo(OuvertureApres(entree)), "la première salle ne s'ouvre pas sur le temps qui suit l'entrée");

            var reference = new Run(PlanDeRun.Lire(run.fichier.text), Butin, graine);
            var attendues = new List<string>();
            for (int s = 0; s < reference.SallesTirees.Count; s++)
            {
                if (s > 0) attendues.Add(HALTE);
                attendues.AddRange(reference.SallesTirees[s]);
            }
            Assert.That(attendues.Count(n => n != HALTE), Is.EqualTo(12));
            Assert.That(attendues.Count(n => n == HALTE), Is.EqualTo(2));

            var jouees = new List<string>();
            int choix = 0;
            bool cuivrePris = false, objetPris = false, secondePrise = false;
            while (reference.Etat != EtatDeRun.Finie)
            {
                string ou;
                if (reference.Etat == EtatDeRun.EnSalle)
                {
                    string nom = salle.fichier.name;
                    ou = "salle " + run.NumeroDeLaSalle + " (" + nom + ")";
                    Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat), ou);
                    Assert.That(salle.EnHalte, Is.False, ou);
                    Assert.That(nom, Is.EqualTo(reference.Salle), "la salle chargée n'est pas celle que le cœur a tirée, " + ou);
                    Assert.That(run.Run.Salle, Is.EqualTo(reference.Salle), ou);
                    jouees.Add(nom);
                    var promesse = reference.Promesse;
                    var (abattus, gain) = Nettoyer();
                    Assert.That(abattus, Is.EqualTo(EnnemisDuFichier(nom)), "la salle jouée n'a pas les ennemis de son fichier, " + ou);
                    reference.Nettoyer();

                    var plan = run.Plan;
                    switch (promesse.Nature)
                    {
                        case NatureDeRecompense.Cuivre:
                            Assert.That(gain, Is.EqualTo(plan.GainParSalle + plan.GainDuCuivre), "la porte « cuivre » ne paie pas son cuivre à l'image du nettoyage, " + ou);
                            Assert.That(seuil.Pose, Is.False, "une salle « cuivre » pose un objet, " + ou);
                            break;
                        case NatureDeRecompense.Objet:
                            Assert.That(gain, Is.EqualTo(plan.GainParSalle), ou);
                            Assert.That(seuil.AuSol, Is.Not.Null, "la salle ne donne pas l'objet que sa porte promettait, " + ou);
                            Assert.That(seuil.AuSol.Emplacement, Is.EqualTo(promesse.Emplacement), "l'objet n'est pas de l'emplacement promis, " + ou);
                            break;
                        default:
                            Assert.That(gain, Is.EqualTo(plan.GainParSalle), ou);
                            Assert.That(seuil.AuSol, Is.Not.Null, "la première salle ne donne pas d'objet");
                            Assert.That(seuil.AuSol.Rarete, Is.Not.EqualTo(Rarete.Commun), "le premier objet de la run est commun");
                            break;
                    }
                    Assert.That(seuil.AuSol, Is.SameAs(reference.AuSeuil), "l'objet du seuil n'est pas celui du cœur, " + ou);
                    Assert.That(run.Cuivre, Is.EqualTo(reference.Bourse.Cuivre), "la bourse n'est pas celle du cœur, " + ou);
                    if (seuil.AuSol != null)
                    {
                        EquiperAuSeuil();
                        Assert.That(reference.EchangerSurLeSeuil(), Is.True);
                    }
                }
                else
                {
                    ou = "halte après la série " + (reference.Serie + 1);
                    Assert.That(reference.Etat, Is.EqualTo(EtatDeRun.ALaHalte));
                    Assert.That(salle.EnHalte, Is.True, "la salle n'est pas une halte, " + ou);
                    Assert.That(run.EnHalte, Is.True, ou);
                    jouees.Add(HALTE);
                    for (int i = 0; i < TEMPS_A_LA_HALTE / PAS; i++)
                    {
                        Image(atteint + PAS);
                        Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Nettoyee), "la halte n'est pas ouverte, " + ou);
                        Assert.That(salle.EnnemisVivants, Is.EqualTo(0), "un ennemi entre dans la halte");
                    }
                    Assert.That(salle.Cercle.enabled, Is.False, "la halte montre le cercle de départ");
                    Assert.That(seuil.Pose, Is.False, "un objet est posé dans la halte");
                }
                LesPortesSontCellesDe(reference, ou);

                int indice = Choisir(reference.Portes, choix++);
                var prise = reference.Portes[indice].Recompense;
                if (prise.HasValue && reference.Etat == EtatDeRun.SurLeSeuil)
                {
                    cuivrePris |= prise.Value.Nature == NatureDeRecompense.Cuivre;
                    objetPris |= prise.Value.Nature == NatureDeRecompense.Objet;
                }
                secondePrise |= indice == 1;
                Franchir(indice);
                reference.Prendre(indice);
                if (reference.Etat == EtatDeRun.Finie) break;
                Assert.That(controle.transform.position, Is.EqualTo(run.PlaceDeDepart), "la porte franchie ne pose pas le héros à sa place de départ, après " + ou);
                if (reference.Etat == EtatDeRun.EnSalle)
                {
                    Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat), "la salle suivante ne s'ouvre pas aussitôt, après " + ou);
                    Assert.That(salle.TempsDOuverture, Is.EqualTo(OuvertureApres(atteint)), "la salle suivante ne s'ouvre pas sur le temps qui suit, après " + ou);
                    Assert.That(salle.Cercle.enabled, Is.False, "la salle suivante montre le cercle de départ, après " + ou);
                }
            }

            Assert.That(run.Finie, Is.True, "la dernière porte ne finit pas la run");
            Assert.That(jouees, Is.EqualTo(attendues), "la run ne traverse pas les salles et les haltes dans l'ordre du cœur");
            Assert.That(run.Run.Recit.Lignes(), Is.EqualTo(reference.Recit.Lignes()), "le récit de la run n'est pas celui du cœur");
            Assert.That(cuivrePris && objetPris && secondePrise, Is.True,
                "l'échantillon n'a pas pris une porte « cuivre », une porte « objet » et la seconde porte : il ne prouve rien");
            Assert.That(run.Departs, Is.EqualTo(1));

            // La durée s'arrête à la fin : celle de l'horloge, de l'entrée dans le cercle à la dernière porte.
            double duree = run.Duree;
            Assert.That(duree, Is.EqualTo((atteint - entree) * DureeDUnTemps).Within(DureeDUnTemps), "la durée de la run n'est pas celle de l'horloge audio");
            Jouer(atteint + PAS, atteint + 8);
            Assert.That(run.Duree, Is.EqualTo(duree), "la durée de la run court encore après sa fin");
        }

        // ------------------------------- la porte

        // La porte franchie garde la vie, la charge de l'ultime, le combo, l'équipement et la bourse ; la salle suivante
        // s'ouvre aussitôt, sur le temps qui suit, sans cercle, le héros à sa place de départ.
        [Test]
        public void LaPorteFranchieGardeLaVieLUltimeLeComboLEquipementEtLaBourse()
        {
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Nettoyer();
            var objet = seuil.AuSol;
            Assert.That(objet, Is.Not.Null, "la première salle ne donne pas d'objet : le test ne prouve rien");
            EquiperAuSeuil();
            controle.Recevoir(1);
            long premier = (long)Math.Ceiling(atteint) + 1;
            GestesJustes(GESTES, premier);
            Image(premier + GESTES - 0.5);

            int vie = controle.PointsDeVie;
            int ultime = controle.Automate.ChargeDeLUltime;
            int valeur = combo.Valeur;
            int plafond = combo.Plafond;
            int cuivre = run.Cuivre;
            Assert.That(vie, Is.LessThan(reglages.pointsDeVie), "le héros a toute sa vie : le test ne prouve rien");
            Assert.That(ultime, Is.GreaterThan(0), "l'ultime est vide : le test ne prouve rien");
            Assert.That(valeur, Is.GreaterThan(0), "le combo est nul : le test ne prouve rien");
            Assert.That(cuivre, Is.GreaterThan(0), "la bourse est vide : le test ne prouve rien");
            Assert.That(equipement.Porte(objet.Emplacement), Is.SameAs(objet));
            string avant = salle.fichier.name;

            Franchir(0);
            Assert.That(run.NumeroDeLaSalle, Is.EqualTo(2));
            Assert.That(salle.fichier.name, Is.Not.EqualTo(avant).And.EqualTo(run.Run.Salle), "la porte franchie ne charge pas la salle suivante");
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat), "la salle suivante ne s'ouvre pas aussitôt");
            Assert.That(salle.TempsDOuverture, Is.EqualTo(OuvertureApres(atteint)), "la salle suivante ne s'ouvre pas sur le temps qui suit");
            Assert.That(salle.Cercle.enabled, Is.False, "la salle suivante montre le cercle");
            Assert.That(controle.transform.position, Is.EqualTo(run.PlaceDeDepart), "le héros n'est pas à sa place de départ");
            Assert.That(controle.PointsDeVie, Is.EqualTo(vie), "la porte franchie rend la vie");
            Assert.That(controle.Automate.ChargeDeLUltime, Is.EqualTo(ultime), "la porte franchie vide l'ultime");
            Assert.That(combo.Valeur, Is.EqualTo(valeur), "la porte franchie remet le combo à zéro");
            Assert.That(combo.Plafond, Is.EqualTo(plafond), "la porte franchie change le plafond porté");
            Assert.That(equipement.Porte(objet.Emplacement), Is.SameAs(objet), "la porte franchie fait perdre l'équipement");
            Assert.That(run.Cuivre, Is.EqualTo(cuivre), "la porte franchie change la bourse");
            Assert.That(relance.Relances, Is.EqualTo(0), "la porte franchie relance");
            Assert.That(seuil.Pose, Is.False, "l'objet laissé reste sur le seuil");
            Assert.That(porte.Ouverte || secondePorte.Ouverte, Is.False, "une porte reste ouverte dans la salle suivante");
        }

        // ------------------------------- ce que l'écran dit de la run

        // Rouge d'abord : le bandeau relié à la run dit, de l'attente à la halte, le rang de la salle sur douze puis son état :
        // « Salle 1 sur 12 » en attente, le compte, la vague, « nettoyée », puis « Halte » après la quatrième salle, et la salle
        // suivante reprend au rang cinq. Le panneau des commandes ne se montre entier qu'avant le départ : une fois la run
        // partie, il ne laisse que le rappel, salle nettoyée et à la halte comprises.
        [Test]
        public void LeBandeauDitLaRunDeLAttenteALaHalteEtLePanneauNeLaisseQueLeRappel()
        {
            const string POINT = " · ";
            var bandeau = Poser(new GameObject("Bandeau d'essai")).AddComponent<BandeauDeLArene>();
            bandeau.heros = controle;
            bandeau.salle = salle;
            bandeau.run = run;
            var panneau = Poser(new GameObject("Panneau d'essai")).AddComponent<PanneauDesCommandes>();
            panneau.heros = controle;
            panneau.salle = salle;
            panneau.run = run;
            panneau.NomDeLaTouche = touche => touche;
            panneau.Fabriquer();
            string Dit()
            {
                bandeau.Actualiser();
                panneau.Actualiser();
                return bandeau.Phrase;
            }
            void RappelSeul(string ou)
            {
                Assert.That(panneau.RappelVisible, Is.True, "le rappel ne se voit pas, " + ou);
                Assert.That(panneau.Visible, Is.False, "le panneau entier se voit, " + ou);
            }

            Assert.That(Dit(), Is.EqualTo("Salle 1 sur 12"), "en attente, le bandeau ne dit pas le rang de la première salle");
            Assert.That(bandeau.Visible, Is.True);
            Assert.That(panneau.Visible, Is.True, "avant le départ, le panneau n'est pas entier");
            Assert.That(panneau.RappelVisible, Is.False);

            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            long avant = salle.TempsAvantLaProchaineVague;
            Assert.That(avant, Is.GreaterThan(0), "le compte ne part pas de la donnée : le test ne prouve rien");
            Assert.That(Dit(), Is.EqualTo("Salle 1 sur 12" + POINT + "vague 1 dans " + avant + " temps"));
            RappelSeul("la run partie");

            for (int i = 0; salle.VaguesParties == 0; i++)
            {
                Assert.That(i, Is.LessThan(TEMPS_MAX_PAR_SALLE / PAS), "la première vague n'entre pas");
                Image(atteint + PAS);
            }
            Assert.That(Dit(), Is.EqualTo("Salle 1 sur 12" + POINT + "vague " + salle.VaguesParties + " sur " + salle.NombreDeVagues));
            Assert.That(salle.VaguesParties, Is.EqualTo(1), "le bandeau ne dit pas la première vague : le test ne prouve rien");

            Nettoyer();
            int numero = 1;
            while (true)
            {
                Assert.That(Dit(), Is.EqualTo("Salle " + numero + " sur 12" + POINT + "nettoyée"));
                RappelSeul("la salle " + numero + " nettoyée");
                if (seuil.AuSol != null) EquiperAuSeuil();
                Franchir(0);
                if (run.EnHalte) break;
                numero++;
                Assert.That(numero, Is.LessThanOrEqualTo(4), "la halte n'arrive pas après la quatrième salle");
                Assert.That(Dit(), Does.StartWith("Salle " + numero + " sur 12" + POINT + "vague "), "la salle suivante ne dit pas son rang et sa vague");
                Nettoyer();
            }
            Assert.That(numero, Is.EqualTo(4));
            Assert.That(salle.EnHalte, Is.True);
            Assert.That(run.NumeroDeLaSalle, Is.EqualTo(4), "à la halte, la run ne dit pas la salle qu'elle suit");
            Assert.That(Dit(), Is.EqualTo("Halte"), "à la halte, le bandeau ne dit que « Halte »");
            RappelSeul("la halte");

            Franchir(0);
            Assert.That(run.EnHalte, Is.False);
            Assert.That(Dit(), Does.StartWith("Salle 5 sur 12" + POINT + "vague "), "après la halte, le bandeau ne reprend pas au rang cinq");
            RappelSeul("la salle d'après la halte");
        }

        // ------------------------------- la mort

        // La mort ramène à la première salle en attente, cercle visible, cases et bourse vides, le héros relevé à sa place ;
        // rien ne repart seul, et la run suivante part du cercle sur une graine neuve.
        [Test]
        public void LaMortRameneALaPremiereSalleCasesEtBourseVidesSurUneGraineNeuve()
        {
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            ulong premiere = run.Run.Graine;
            Nettoyer();
            EquiperAuSeuil();
            Franchir(0);
            Image(atteint + PAS);
            Assert.That(run.NumeroDeLaSalle, Is.EqualTo(2));
            Assert.That(run.Cuivre, Is.GreaterThan(0), "la bourse est vide : le test ne prouve rien");
            Assert.That(equipement.Equipement.Portes, Is.Not.Empty, "le héros ne porte rien : le test ne prouve rien");

            controle.Recevoir(controle.PointsDeVie);
            Assert.That(controle.Tombe, Is.True);
            relance.Relancer();
            Assert.That(run.Partie, Is.False, "la mort ne clôt pas la run");
            Assert.That(run.NumeroDeLaSalle, Is.EqualTo(1));
            Assert.That(run.Cuivre, Is.EqualTo(0), "la mort ne vide pas la bourse");
            Assert.That(equipement.Equipement.Portes, Is.Empty, "la mort ne vide pas les cases");
            Assert.That(combo.Plafond, Is.EqualTo(Butin.CouchesSansObjet));
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Attente));
            Assert.That(salle.Cercle.enabled, Is.True, "la première salle ne montre pas son cercle");
            Assert.That(porte.Ouverte || secondePorte.Ouverte, Is.False);
            Assert.That(seuil.Pose, Is.False);
            Assert.That(controle.Tombe, Is.False);
            Assert.That(controle.PointsDeVie, Is.EqualTo(reglages.pointsDeVie));
            Assert.That(controle.transform.position, Is.EqualTo(relance.PlaceDeDepart));

            Jouer(atteint + PAS, atteint + 20);
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Attente), "la run repart seule après la mort");
            Assert.That(run.Partie, Is.False);

            EntrerDansLeCercle(Math.Floor(atteint) + 1);
            Assert.That(run.Departs, Is.EqualTo(2));
            Assert.That(run.Run.Graine, Is.EqualTo((ulong)horloge.EchantillonsJoues), "la run suivante ne part pas sur les échantillons joués à l'entrée");
            Assert.That(run.Run.Graine, Is.Not.EqualTo(premiere), "la run suivante reprend la graine de la morte");
            Assert.That(run.NumeroDeLaSalle, Is.EqualTo(1));
            Assert.That(salle.fichier.name, Is.EqualTo(run.Run.SallesTirees[0][0]), "la run suivante ne commence pas par sa première salle");
        }

        // ------------------------------- la bourse

        // Rouge d'abord : le compteur dit « 0 cuivre » avant le départ, et rien ne sonne. À l'image où la première salle est
        // nettoyée, il dit le cuivre de la bourse de la run et une note sonne ; rien de plus aux images suivantes. Une salle
        // « cuivre » fait sonner une note de plus, et le texte suit. La mort ramène « 0 cuivre », sans note.
        [Test]
        public void LeCompteurDitLeCuivreDeLaBourseEtUneNoteSonneAChaqueGain()
        {
            Assert.That(bourse.Texte, Is.Not.Null, "le compteur n'est pas fabriqué");
            Assert.That(bourse.Ecrit, Is.EqualTo("0 cuivre"), "avant le départ, le compteur ne dit pas « 0 cuivre »");
            Assert.That(bourse.NotesJouees, Is.EqualTo(0));
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Assert.That(bourse.Ecrit, Is.EqualTo("0 cuivre"), "la run partie, le compteur ne dit plus « 0 cuivre »");
            Assert.That(bourse.NotesJouees, Is.EqualTo(0), "une note sonne au départ de la run");

            var (_, gain) = Nettoyer();
            Assert.That(gain, Is.GreaterThan(0), "la première salle ne paie rien : le test ne prouve rien");
            Assert.That(run.Run.Bourse.Cuivre, Is.EqualTo(run.Cuivre));
            Assert.That(bourse.Ecrit, Is.EqualTo(run.Run.Bourse.Cuivre + " cuivre"), "à l'image du nettoyage, le compteur ne dit pas le cuivre de la bourse");
            Assert.That(bourse.NotesJouees, Is.EqualTo(1), "à l'image du nettoyage, une seule note ne sonne pas");
            int premier = run.Cuivre;
            Jouer(atteint + PAS, atteint + 8);
            Assert.That(bourse.Ecrit, Is.EqualTo(premier + " cuivre"), "le compteur bouge aux images suivantes");
            Assert.That(bourse.NotesJouees, Is.EqualTo(1), "une note sonne encore aux images suivantes");

            // Les salles passées par une porte d'objet jusqu'à ce qu'une porte « cuivre » soit proposée : chacune paie son gain
            // de salle, une note sonne, et le compteur suit.
            int nettoyees = 1;
            while (!run.Run.Portes.Any(p => p.Recompense.HasValue && p.Recompense.Value.Nature == NatureDeRecompense.Cuivre))
            {
                Assert.That(nettoyees, Is.LessThan(4), "aucune porte « cuivre » avant la halte : le test ne prouve rien");
                Franchir(Choisir(run.Run.Portes, 1));
                Assert.That(run.Run.Etat, Is.EqualTo(EtatDeRun.EnSalle), "la porte d'objet ne mène pas à une salle");
                var (_, gainDeSalle) = Nettoyer();
                nettoyees++;
                Assert.That(gainDeSalle, Is.EqualTo(run.Plan.GainParSalle), "une salle « objet » ne paie pas son gain de salle");
                Assert.That(bourse.Ecrit, Is.EqualTo(run.Cuivre + " cuivre"), "le compteur ne suit pas la bourse à la salle " + nettoyees);
                Assert.That(bourse.NotesJouees, Is.EqualTo(nettoyees), "la salle " + nettoyees + " ne fait pas sonner une note");
            }

            int avant = run.Cuivre;
            Franchir(Choisir(run.Run.Portes, 0));
            Assert.That(run.Run.Promesse.Nature, Is.EqualTo(NatureDeRecompense.Cuivre), "la porte prise ne promet pas de cuivre : le test ne prouve rien");
            Assert.That(bourse.Ecrit, Is.EqualTo(avant + " cuivre"), "passer la porte change le compteur");
            Assert.That(bourse.NotesJouees, Is.EqualTo(nettoyees), "passer la porte fait sonner une note");
            var (_, gainDuCuivre) = Nettoyer();
            Assert.That(gainDuCuivre, Is.EqualTo(run.Plan.GainParSalle + run.Plan.GainDuCuivre), "la salle « cuivre » ne paie pas son cuivre");
            Assert.That(bourse.Ecrit, Is.EqualTo((avant + gainDuCuivre) + " cuivre"), "la salle « cuivre » ne change pas le compteur");
            Assert.That(bourse.NotesJouees, Is.EqualTo(nettoyees + 1), "la salle « cuivre » ne fait pas sonner une note de plus");
            int total = run.Cuivre;
            Jouer(atteint + PAS, atteint + 8);
            Assert.That(bourse.NotesJouees, Is.EqualTo(nettoyees + 1), "une note sonne aux images qui suivent la salle « cuivre »");
            Assert.That(bourse.Ecrit, Is.EqualTo(total + " cuivre"));

            int notes = bourse.NotesJouees;
            controle.Recevoir(controle.PointsDeVie);
            relance.Relancer();
            Image(atteint + PAS);
            Assert.That(total, Is.GreaterThan(0), "la bourse est vide avant la mort : le test ne prouve rien");
            Assert.That(run.Cuivre, Is.EqualTo(0));
            Assert.That(bourse.Ecrit, Is.EqualTo("0 cuivre"), "la mort ne ramène pas « 0 cuivre »");
            Assert.That(bourse.NotesJouees, Is.EqualTo(notes), "la mort fait sonner une note");
        }

        // `Brancher` s'abonne une seule fois : appelé deux fois de plus, un gain ne sonne qu'une note.
        [Test]
        public void LaBourseNeSonneQuUneNoteParGainMemeBrancheeTroisFois()
        {
            bourse.Brancher();
            bourse.Brancher();
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            var (_, gain) = Nettoyer();
            Assert.That(gain, Is.GreaterThan(0), "la première salle ne paie rien : le test ne prouve rien");
            Assert.That(bourse.NotesJouees, Is.EqualTo(1), "la bourse branchée plusieurs fois sonne plusieurs notes pour un gain");
        }

        static bool RectsPres(Rect a, Rect b) =>
            Mathf.Abs(a.xMin - b.xMin) < 0.01f && Mathf.Abs(a.yMin - b.yMin) < 0.01f && Mathf.Abs(a.xMax - b.xMax) < 0.01f && Mathf.Abs(a.yMax - b.yMax) < 0.01f;

        // Le compteur est où sa fonction le pose, sur un écran de `hauteur` pixels : à `ecartALaDroiteDesCases` à droite des
        // cases, à leur hauteur, sans en toucher aucune ; ce que la fonction calcule est ce que la toile fabrique.
        [Test]
        public void LeCompteurEstADroiteDesCasesALeurHauteurSansLesToucher()
        {
            const float LARGEUR = 1600, HAUTEUR = 900;
            Assert.That(cases.Cases, Is.Not.Empty, "les cases ne sont pas fabriquées : le test ne prouve rien");
            var rect = bourse.Texte.rectTransform;
            Assert.That(rect.anchorMin, Is.EqualTo(rect.anchorMax), "le compteur n'est pas ancré en un seul point");
            var ancre = new Vector2(rect.anchorMin.x * LARGEUR, rect.anchorMin.y * HAUTEUR);
            var vu = new Rect(ancre + rect.anchoredPosition - Vector2.Scale(rect.pivot, rect.sizeDelta), rect.sizeDelta);
            var voulu = BourseDuHeros.Rectangle(reglagesDeLaRun, reglagesDuButin, reglages, couches, Butin.Emplacements.Count, HAUTEUR);
            Assert.That(RectsPres(vu, voulu), Is.True, "le compteur " + vu + " n'est pas où sa fonction le pose : " + voulu);

            var rangee = EmplacementsDuHeros.Rectangle(reglagesDuButin, reglages, couches, cases.Cases.Count, HAUTEUR);
            Assert.That(vu.xMin - rangee.xMax, Is.EqualTo(reglagesDeLaRun.ecartALaDroiteDesCases).Within(0.01f), "le compteur n'est pas à l'écart des réglages, à droite des cases");
            Assert.That(vu.yMax, Is.EqualTo(rangee.yMax).Within(0.01f), "le compteur n'est pas du même haut que les cases");
            Assert.That(vu.height, Is.EqualTo(rangee.height).Within(0.01f), "le compteur n'a pas la hauteur des cases");
            Assert.That(vu.width, Is.EqualTo(reglagesDeLaRun.largeurDuCompteur).Within(0.01f));
            Assert.That(vu.Overlaps(rangee), Is.False, "le compteur touche les cases");
            foreach (var une in cases.Cases)
            {
                var r = une.rectTransform;
                var coin = new Vector2(r.anchorMin.x * LARGEUR, r.anchorMin.y * HAUTEUR) + r.anchoredPosition - Vector2.Scale(r.pivot, r.sizeDelta);
                Assert.That(vu.Overlaps(new Rect(coin, r.sizeDelta)), Is.False, "le compteur touche une case");
            }
            Assert.That(bourse.Texte.fontSize, Is.EqualTo(reglagesDeLaRun.tailleDuTexteDuCompteur));
            Assert.That(bourse.Texte.color, Is.EqualTo(reglagesDeLaRun.couleurDuCompteur));
            Assert.That(bourse.Texte.alignment, Is.EqualTo(TextAnchor.MiddleLeft), "le texte n'est pas aligné à gauche");
        }

        // La toile du compteur ne reçoit aucune entrée, passe sous la pause et l'écran de mort, et n'est fabriquée qu'une fois.
        [Test]
        public void LaToileDeLaBourseNeRecoitAucuneEntreeEtPasseSousLaPauseEtLEcranDeMort()
        {
            var toile = bourse.Toile;
            Assert.That(toile, Is.Not.Null, "le compteur n'a pas de toile");
            Assert.That(toile.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
            Assert.That(toile.sortingOrder, Is.LessThan(EcranDuTemps.ORDRE_DE_LA_TOILE - 1), "la toile passe au-dessus de la pause ou de l'écran de mort");
            var graphiques = toile.GetComponentsInChildren<UnityEngine.UI.Graphic>(true);
            Assert.That(graphiques, Is.Not.Empty, "la toile n'a aucun graphique : le contrôle ne prouve rien");
            Assert.That(graphiques.Where(g => g.raycastTarget), Is.Empty, "un graphique de la toile reçoit les entrées");
            Assert.That(bourse.GetComponentsInChildren<UnityEngine.UI.GraphicRaycaster>(true), Is.Empty, "la toile pose un GraphicRaycaster");
            Assert.That(bourse.GetComponentsInChildren<UnityEngine.EventSystems.EventSystem>(true), Is.Empty, "la bourse pose un EventSystem");
            bourse.Actualiser();
            Assert.That(bourse.Toile, Is.SameAs(toile), "la toile est refabriquée");
        }

        // ------------------------------- la durée

        // La durée de la run est celle de l'horloge audio, au temps près, sans les quarante temps d'une pause ; la même
        // mesure qui compterait la pause s'en écarte de quarante temps.
        [Test]
        public void LaDureeDeLaRunEstCelleDeLHorlogeAudioPausesRetirees()
        {
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            double depart = atteint;
            Assert.That(run.Duree, Is.EqualTo(0), "la run a une durée à son départ");
            Jouer(atteint + PAS, depart + 12);
            controle.SuspendreLeCombat(true);
            Jouer(atteint + PAS, depart + 12 + TEMPS_DE_PAUSE);
            controle.SuspendreLeCombat(false);
            Jouer(atteint + PAS, depart + 12 + TEMPS_DE_PAUSE + 8);

            double joue = (atteint - depart) * DureeDUnTemps;
            Assert.That(run.Duree, Is.EqualTo(joue - TEMPS_DE_PAUSE * DureeDUnTemps).Within(DureeDUnTemps), "la durée de la run n'est pas celle de l'horloge, pause retirée");
            Assert.That(joue - run.Duree, Is.GreaterThan((TEMPS_DE_PAUSE - 1) * DureeDUnTemps), "la pause est comptée dans la durée de la run");
        }
    }
}
