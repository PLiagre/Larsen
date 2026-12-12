using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Larsen.Tests
{
    // Le fichier du joueur, sur la scène d'essai de la run : chaque test pose le sien dans un dossier temporaire, jamais
    // celui de la machine.
    //   - Une rencontre s'écrit à l'image où l'étal de la halte est dressé, pas avant : le fichier vaut alors l'état du
    //     cœur, et relu il garde le répertoire du départ plus les objets de l'étal.
    //   - Un choix s'écrit à l'image où la fin est notée, puis chaque fois qu'il change ; la relance garde le dernier, le
    //     porte, et le fichier le garde toujours.
    //   - Un second lancement, sur un équipement et une run neufs, retrouve le répertoire et l'objet gardé dans sa case
    //     avant tout cercle.
    //   - Un fichier absent, vide ou abîmé est un départ que le journal dit ; une ligne qui nomme un objet hors du butin
    //     est ignorée et dite ; un gardé de trop reste connu et dit.
    //   - Sans chemin, rien ne se lit ni ne s'écrit, et hors du jeu le chemin par défaut n'existe pas.
    public class FichierDuJoueurTests : RunEnSceneEnEssai
    {
        const string HACHE = "hache-du-grand-ampli";
        const string PERLE = "perle-de-verre";
        const string DEBUT_DU_JOURNAL = "^SAUVEGARDE : ";
        // Un fichier qui ne connaît que la hache : la première salle la donne, les portes ne proposent plus que le cuivre, et
        // l'étal de la halte, tiré hors de ce qui est porté, ne montre que des objets que le joueur ne connaît pas.
        const string SEULE_LA_HACHE = "connu " + HACHE + "\n";

        Objet Nomme(string nom)
        {
            var objet = Butin.Trouver(nom);
            Assert.That(objet, Is.Not.Null, "le butin du jeu ne porte pas « " + nom + " »");
            return objet;
        }

        // L'état que le fichier à `chemin` contient, relu par le cœur.
        EtatDuJoueur Relire(string chemin)
        {
            Assert.That(File.Exists(chemin), Is.True, "le fichier du joueur n'existe pas : " + chemin);
            return EtatDuJoueur.Lire(File.ReadAllText(chemin), Butin);
        }

        // Le héros ne porte rien, rien n'est gardé, le fichier n'est pas dit lu, et le répertoire de la run est
        // exactement celui du départ du butin.
        void EstUnDepart(string ou)
        {
            Assert.That(run.EtatDuJoueur.Repertoire.Select(o => o.Nom), Is.EquivalentTo(Butin.Depart.Select(o => o.Nom)), ou + " : le répertoire n'est pas celui du départ du butin");
            Assert.That(run.EtatDuJoueur.Repertoire.Count, Is.EqualTo(9), ou + " : le départ du butin n'a pas neuf objets");
            Assert.That(run.EtatDuJoueur.Gardes, Is.Empty, ou + " : un objet est gardé");
            Assert.That(equipement.Equipement.Portes, Is.Empty, ou + " : le héros porte un objet");
            Assert.That(run.FichierDuJoueurLu, Is.False, ou + " : le fichier est dit lu");
        }

        // Rouge d'abord : le fichier ne change pas avant la halte, puis, à l'image où l'étal est dressé, il vaut l'état du
        // cœur. Relu, son répertoire est la hache plus chaque rencontre de l'étal, et rien n'y est gardé.
        [Test]
        public void UneRencontreSEcritALImageOuLEtalEstDresse()
        {
            string chemin = UtiliserUnFichierDuJoueur(SEULE_LA_HACHE);
            AllerJusquALaPorteDeLaHalte();
            Assert.That(File.ReadAllText(chemin), Is.EqualTo(SEULE_LA_HACHE), "le fichier du joueur change avant la halte");

            EntrerDansLaHalte();
            var rencontres = run.Run.Rencontres;
            Assert.That(rencontres, Is.Not.Empty, "l'étal ne fait rien rencontrer : le test ne prouve rien");
            Assert.That(File.ReadAllText(chemin), Is.EqualTo(run.EtatDuJoueur.Ecrire()), "le fichier n'est pas l'état du cœur à l'entrée de la halte");

            var relu = Relire(chemin);
            var attendus = Butin.Objets.Where(o => o.Nom == HACHE || rencontres.Contains(o)).ToList();
            Assert.That(attendus, Has.Count.EqualTo(1 + rencontres.Count), "une rencontre est déjà connue : le test ne prouve rien");
            Assert.That(relu.Repertoire, Is.EqualTo(attendus), "le répertoire relu n'est pas la hache plus les rencontres");
            Assert.That(relu.Gardes, Is.Empty, "le fichier de l'entrée de la halte garde un objet");
        }

        // Le fichier ne garde un choix qu'à la fin de la run : la fin notée, le plus rare ; le choix changé, le nouveau, tout
        // de suite ; la relance le porte, et le fichier le garde toujours.
        [Test]
        public void UnChoixSEcritALImageOuIlEstFaitEtQuandIlChange()
        {
            string chemin = UtiliserUnFichierDuJoueur(SEULE_LA_HACHE);
            AllerJusquALaPorteDeLaHalte();
            EntrerDansLaHalte();
            var hache = Nomme(HACHE);
            Assert.That(equipement.Porte(hache.Emplacement), Is.SameAs(hache), "le héros ne porte pas la hache à la halte : le test ne prouve rien");
            var rencontre = run.Run.Rencontres.FirstOrDefault(o => o.Emplacement != hache.Emplacement);
            Assert.That(rencontre, Is.Not.Null, "l'étal n'a aucun objet d'un autre emplacement que la hache : le test ne prouve rien");
            equipement.Echanger(rencontre.Emplacement, rencontre);

            Franchir(0);
            Assert.That(run.Run.Etat, Is.EqualTo(EtatDeRun.EnSalle), "la porte de la halte ne mène pas à une salle");
            Assert.That(run.FinNotee, Is.False, "la fin est notée avant la chute");
            controle.Recevoir(controle.PointsDeVie);
            Assert.That(controle.Tombe, Is.True);
            Image(atteint + PAS);

            Assert.That(run.FinNotee, Is.True, "la fin n'est pas notée à l'image qui suit la chute");
            Assert.That(run.ObjetsDeLaFin, Has.Count.EqualTo(2), "le héros ne porte pas deux objets à la fin : le test ne prouve rien");
            var premier = LePlusRare(run.ObjetsDeLaFin);
            Assert.That(run.Choix, Is.SameAs(premier), "le choix de la fin n'est pas le plus rare");
            Assert.That(Relire(chemin).Gardes, Is.EqualTo(new[] { premier }), "le fichier ne garde pas l'objet choisi à l'image où la fin est notée");

            Assert.That(run.ChangerLeChoix(1), Is.True, "le choix ne change pas");
            var nouveau = run.Choix;
            Assert.That(nouveau, Is.Not.SameAs(premier), "le choix est resté le même : le test ne prouve rien");
            Assert.That(Relire(chemin).Gardes, Is.EqualTo(new[] { nouveau }), "le fichier ne garde pas le nouveau choix tout de suite");

            relance.Relancer();
            SeulLeGardeEstPorte(nouveau, "après la relance");
            Assert.That(Relire(chemin).Gardes, Is.EqualTo(new[] { nouveau }), "le fichier ne garde plus le choix après la relance");
        }

        // Un second lancement : un équipement, une run et des cases neufs lisent le même fichier. Avant tout cercle, le
        // répertoire est celui du fichier, dans l'ordre du butin, et l'objet gardé est porté, dans sa case. Le fichier est
        // écrit dans le désordre, avec des fins de ligne Windows.
        [Test]
        public void UnSecondLancementRetrouveLeRepertoireEtLObjetGardeDansSaCaseAvantLeCercle()
        {
            string chemin = CheminDUnFichierDuJoueur();
            Directory.CreateDirectory(Path.GetDirectoryName(chemin));
            File.WriteAllText(chemin, "connu faux-a-cable\r\ngarde broigne-a-fusibles\nconnu " + HACHE + "\r\nconnu cape-de-suie\n");

            var equipementNeuf = Poser(new GameObject("Équipement du second lancement")).AddComponent<EquipementDuHeros>();
            equipementNeuf.fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            Assert.That(equipementNeuf.Preparer(), Is.True, "le fichier d'objets du jeu est refusé : " + equipementNeuf.Refus);
            var runNeuve = Poser(new GameObject("Run du second lancement")).AddComponent<ControleDeLaRun>();
            runNeuve.fichier = run.fichier;
            runNeuve.salles = run.salles;
            runNeuve.lieux = run.lieux;
            runNeuve.salle = salle;
            runNeuve.heros = controle;
            runNeuve.horloge = horloge;
            runNeuve.equipement = equipementNeuf;
            runNeuve.seuil = seuil;
            runNeuve.reglages = reglagesDeLaRun;
            runNeuve.boss = boss;
            var casesNeuves = Poser(new GameObject("Cases du second lancement")).AddComponent<EmplacementsDuHeros>();
            casesNeuves.equipement = equipementNeuf;
            casesNeuves.reglages = reglagesDuButin;
            casesNeuves.combo = combo;

            runNeuve.UtiliserLeFichierDuJoueur(chemin);
            Assert.That(runNeuve.Preparer(), Is.True, "la run du second lancement ne se prépare pas : " + runNeuve.Refus);

            Assert.That(runNeuve.Partie, Is.False, "la run du second lancement est partie sans cercle");
            Assert.That(runNeuve.FichierDuJoueurLu, Is.True, "le fichier du joueur n'est pas lu");
            Assert.That(runNeuve.Repertoire.Select(o => o.Nom), Is.EqualTo(new[] { "faux-a-cable", HACHE, "cape-de-suie", "broigne-a-fusibles" }),
                "le répertoire n'est pas celui du fichier, dans l'ordre du butin");
            Assert.That(equipementNeuf.Equipement.Portes.Select(o => o.Nom), Is.EqualTo(new[] { "broigne-a-fusibles" }), "le héros ne porte pas seulement la broigne gardée");

            casesNeuves.Actualiser();
            Assert.That(casesNeuves.Cases, Has.Count.EqualTo(equipementNeuf.Butin.Emplacements.Count));
            bool armureVue = false;
            for (int i = 0; i < equipementNeuf.Butin.Emplacements.Count; i++)
            {
                bool armure = equipementNeuf.Butin.Emplacements[i] == "armure";
                armureVue |= armure;
                var attendue = armure ? reglagesDuButin.couleursDesRaretes[(int)Rarete.Rare] : reglagesDuButin.couleurDUneCaseVide;
                Assert.That(casesNeuves.Cases[i].color, Is.EqualTo(attendue), "la case « " + equipementNeuf.Butin.Emplacements[i] + " » n'a pas la couleur attendue");
            }
            Assert.That(armureVue, Is.True, "le butin n'a pas d'emplacement « armure » : le test ne prouve rien");
            Assert.That(equipementNeuf.Equipement.Porte("armure")?.Nom, Is.EqualTo("broigne-a-fusibles"), "la broigne gardée n'est pas portée dans son emplacement");
        }

        // Sans fichier, la partie part des neuf objets de départ, rien de gardé ni de porté, et le journal le dit.
        [Test]
        public void UnFichierAbsentEstUnDepartEtLeJournalLeDit()
        {
            LogAssert.Expect(LogType.Log, new Regex(DEBUT_DU_JOURNAL));
            UtiliserUnFichierDuJoueur(null);
            EstUnDepart("fichier absent");
        }

        // Un fichier vide, sans objet, d'une clé inconnue, d'une ligne sans nom ou d'un objet nommé deux fois est refusé par
        // le cœur : c'est un départ, et le journal le dit.
        [TestCase("")]
        [TestCase("   \n# rien\n")]
        [TestCase("objet hache-du-grand-ampli")]
        [TestCase("garde")]
        [TestCase("connu hache-du-grand-ampli\nconnu hache-du-grand-ampli")]
        public void UnFichierVideOuAbimeEstUnDepartEtLeJournalLeDit(string texte)
        {
            LogAssert.Expect(LogType.Warning, new Regex(DEBUT_DU_JOURNAL));
            UtiliserUnFichierDuJoueur(texte);
            EstUnDepart("fichier « " + texte + " »");
        }

        // Une ligne qui nomme un objet que le butin ne connaît plus est ignorée, et le warning nomme l'objet ; le reste du
        // fichier est lu.
        [Test]
        public void UnNomHorsDuButinEstIgnoreEtDit()
        {
            LogAssert.Expect(LogType.Warning, new Regex(DEBUT_DU_JOURNAL + ".*tambour-disparu"));
            UtiliserUnFichierDuJoueur("connu " + HACHE + "\nconnu tambour-disparu\ngarde " + PERLE + "\n");
            var perle = Nomme(PERLE);
            Assert.That(run.FichierDuJoueurLu, Is.True, "le fichier n'est pas lu");
            Assert.That(run.EtatDuJoueur.Repertoire, Is.EqualTo(new[] { Nomme(HACHE), perle }), "le répertoire n'est pas la hache et la perle");
            Assert.That(run.EtatDuJoueur.Gardes, Is.EqualTo(new[] { perle }), "la perle n'est pas gardée");
            Assert.That(equipement.Equipement.Portes, Is.EqualTo(new[] { perle }), "la perle gardée n'est pas portée");
        }

        // Le plan ne garde qu'un objet : le premier gardé l'est, le second reste connu sans être gardé, et le warning le nomme.
        [Test]
        public void UnGardeDeTropResteConnuEtLeJournalLeDit()
        {
            Assert.That(run.Plan.Garde, Is.EqualTo(1), "le plan de la run ne garde pas un seul objet : le test ne prouve rien");
            LogAssert.Expect(LogType.Warning, new Regex(DEBUT_DU_JOURNAL + ".*" + PERLE));
            UtiliserUnFichierDuJoueur("garde " + HACHE + "\ngarde " + PERLE + "\n");
            var hache = Nomme(HACHE);
            var perle = Nomme(PERLE);
            Assert.That(run.FichierDuJoueurLu, Is.True, "le fichier n'est pas lu");
            Assert.That(run.EtatDuJoueur.Gardes, Is.EqualTo(new[] { hache }), "le gardé n'est pas seulement la hache, la première ligne");
            Assert.That(run.EtatDuJoueur.Repertoire, Is.EqualTo(new[] { hache, perle }), "la perle n'est pas restée connue");
            Assert.That(equipement.Equipement.Portes, Is.EqualTo(new[] { hache }), "le héros ne porte pas seulement la hache");
        }

        // Sans chemin, rien ne se lit ni ne s'écrit, sans journal ; hors du jeu, le chemin par défaut n'existe pas, donc les
        // tests ne touchent jamais le fichier du joueur de la machine.
        [Test]
        public void SansCheminRienNeSEcrit()
        {
            var fichier = new FichierDuJoueur(null);
            var plan = PlanDeRun.Lire(run.fichier.text);
            var lu = fichier.Lire(Butin, plan, out bool fichierLu);
            Assert.That(fichierLu, Is.False, "un fichier sans chemin est dit lu");
            Assert.That(lu.Repertoire.Select(o => o.Nom), Is.EquivalentTo(Butin.Depart.Select(o => o.Nom)), "sans chemin, le répertoire n'est pas celui du départ");
            Assert.That(lu.Gardes, Is.Empty, "sans chemin, un objet est gardé");
            Assert.That(() => fichier.Enregistrer(lu), Throws.Nothing, "l'écriture sans chemin lève");
            LogAssert.NoUnexpectedReceived();
            Assert.That(FichierDuJoueur.CheminParDefaut, Is.Null, "hors du jeu, le fichier du joueur a un chemin par défaut");
        }
    }
}
