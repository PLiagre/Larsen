using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // La run en scène, loin de l'arène : un vrai héros, son morceau sur une horloge audio posée par le test, son combo et
    // ce qu'il porte, une salle à deux portes, le butin du seuil, la relance, le boss du jeu et la run, reliée au fichier de
    // run du jeu, aux vingt-quatre salles livrées, aux places des deux lieux et au boss. Les ennemis sont abattus par le
    // test, chacun à l'image qui suit son entrée ; chaque part du boss est vidée d'un coup à l'image où sa phase entre. La
    // run se joue à la fonderie, le seul lieu du fichier du jeu.
    //   - Le fichier de run complet, gardé hors du build, reprend les lieux et les chiffres du fichier d'essai à lieux du
    //     cœur, contraintes et lignes de butin comprises, nomme les vingt-quatre salles livrées, le premier boss à la
    //     fonderie et le sonneur aux Orgues. Le fichier de run du jeu n'en garde que la fonderie, ses séries et son boss,
    //     avec les mêmes chiffres. Sans boss qui se joue, avec un boss d'un autre nom, ou (sur le fichier complet) avec un
    //     lieu dont le boss n'est pas relié, le fichier est refusé. Le tableau de ses contraintes et de son butin dans
    //     docs/REGLES.md lui est égal.
    //   - Une run jouée traverse les douze salles et les trois haltes dans l'ordre que le cœur tire pour la graine lue à
    //     l'entrée dans le cercle, chaque salle jouant son fichier, puis le boss, puis finit. Une run du cœur, menée à côté
    //     sur la même graine avec les mêmes choix, en donne la référence : mêmes salles, mêmes portes, même objet, même
    //     bourse, même récit. Les deux portes promettent deux récompenses différentes, et la salle nettoyée donne ce que
    //     promettait la porte prise : l'objet de l'emplacement, ou le cuivre en plus, à l'image du nettoyage. À chaque
    //     halte, le héros entre la vie pleine et achète à l'étal, le moins cher d'abord, tant que sa bourse le permet, et la
    //     run du cœur fait les mêmes achats. Seule la troisième halte a la porte « boss », et elle n'a qu'elle.
    //   - La porte franchie garde la vie, l'ultime, le combo, l'équipement et la bourse, et ouvre la salle suivante sur le
    //     temps qui suit, sans cercle. La porte du boss les garde aussi, change de morceau et engage le boss, dont le plan part
    //     sur les couches voulues de l'ancien, l'intensité gardée. La mort ramène à la première salle en attente, cases et bourse vides,
    //     et la run suivante part sur une graine neuve ; après un achat à la halte, elle vide aussi l'objet acheté ; au
    //     boss, la run du cœur meurt et la suivante repart sur le morceau des salles.
    //   - Un fichier de run sans salle, ou qui nomme une salle qu'aucun fichier ne porte, est refusé : la run ne part pas.
    //   - Le bandeau relié à la run dit son rang et son état de l'attente à la halte, et le panneau des commandes ne laisse
    //     que le rappel une fois la run partie.
    //   - Le compteur de la bourse, relié à la run, aux cases et au morceau, dit « 0 cuivre » avant le départ, le cuivre de
    //     la bourse à l'image où la salle est nettoyée (une note sonne à chaque gain, pas aux images suivantes), et
    //     « 0 cuivre » après la mort. Il est à droite des cases, à leur hauteur, sans les toucher ; sa toile ne reçoit
    //     aucune entrée et passe sous la pause et l'écran de mort.
    //   - La durée de la run est celle de l'horloge audio, pauses retirées, au temps près, et s'arrête à la fin ; de part et
    //     d'autre du changement de morceau, elle égale les échantillons joués moins ceux passés combat suspendu, à
    //     l'échantillon près.
    //   - Les mots des portes, reliés à la run, à la salle et à une caméra posée au-dessus de la salle, disent à chaque
    //     salle nettoyée et à chaque halte exactement le mot de chaque porte proposée (« cuivre », le nom d'un emplacement,
    //     « halte » après la quatrième, la huitième et la douzième salle, « boss » à la troisième halte) ; ils se taisent en
    //     combat, la pause ouverte, le héros tombé, la caméra tournée ailleurs, la run finie et après la mort.
    //   - L'écran de fin s'ouvre à la chute du boss et pas avant, dit les douze salles, la durée de l'horloge (pause
    //     retirée) et le meilleur combo ; son geste, après le délai, ramène la première salle en attente, les cases et la
    //     bourse vides et le morceau des salles, puis une nouvelle run part sur une graine neuve. Ce geste, par les vraies
    //     entrées, ne fait ni dasher ni frapper le héros. Le bandeau et le panneau des commandes se taisent sous lui.
    public class RunEnSceneTests : RunEnSceneEnEssai
    {
        const string BOSS = "boss";

        // ------------------------------- le fichier du jeu

        // Le fichier de run complet, gardé hors du build pour les tests du code gelé des lieux, est accepté sur la scène avec
        // les vingt-quatre salles livrées et ses deux boss reliés, et suit le fichier d'essai à lieux du cœur,
        // `essai-lieux.txt` : les deux mêmes lieux, dans le même ordre, chacun en trois séries qui jouent autant de salles que
        // celles de l'essai. La fonderie nomme les douze salles de `Salles/Run/`, chacune dans sa série, et le boss du jeu par
        // son fichier : douze salles, trois haltes, la dernière avant le boss, comme le lieu d'essai. Les Orgues nomment les
        // douze salles de `Salles/Orgues/`, chacune dans sa série, et le sonneur par son fichier : douze salles, trois haltes,
        // la dernière avant lui, comme le lieu d'essai. Le reste vient de l'essai : les gains, les prix, le nombre d'objets
        // gardés (un), les quatre contraintes (nom, effet, valeur, dans l'ordre) et les poids des trois lignes de butin. Sa
        // première ligne de butin paie mieux que le fichier d'objets du jeu : la run du cœur partirait sinon refusée.
        [Test]
        public void LeFichierDeRunCompletReprendLesChiffresDEssaiEtNommeSesDeuxLieux()
        {
            Assert.That(run.salles.Select(f => f.name), Is.EqualTo(NOMS_DES_SALLES.Concat(NOMS_DES_SALLES_DES_ORGUES)), "les salles livrées ne sont pas les vingt-quatre attendues");
            var surLeComplet = RunSansSonBoss(FichierComplet());
            surLeComplet.boss = boss;
            // Aucun fichier du joueur : la run ne lit pas celui de la machine.
            surLeComplet.UtiliserLeFichierDuJoueur(null);
            var jeu = surLeComplet.Plan;
            Assert.That(jeu, Is.Not.Null, "le fichier de run complet est refusé : " + surLeComplet.Refus);
            var essai = PlanDeRun.LireFichier(Path.Combine(Application.dataPath, "..", "..", "coeur", "runs", "essai-lieux.txt"));

            Assert.That(jeu.Lieux.Select(l => l.Nom), Is.EqualTo(new[] { FONDERIE, ORGUES }), "le fichier de run complet n'a pas ses deux lieux, la fonderie puis les orgues");
            Assert.That(jeu.Lieux.Select(l => l.Nom), Is.EqualTo(essai.Lieux.Select(l => l.Nom)), "les lieux du fichier complet ne sont pas ceux de l'essai");
            var prefixes = new[] { "serie-{0}-", "orgues-{0}-" };
            var nomme = new[] { NOMS_DES_SALLES, NOMS_DES_SALLES_DES_ORGUES };
            for (int l = 0; l < jeu.Lieux.Count; l++)
            {
                var lieu = jeu.Lieux[l];
                var lieuDEssai = essai.Lieux[l];
                Assert.That(lieu.Series.Count, Is.EqualTo(lieuDEssai.Series.Count).And.EqualTo(3), "le lieu " + lieu.Nom + " n'a pas trois séries");
                for (int s = 0; s < lieu.Series.Count; s++)
                {
                    Assert.That(lieu.Series[s].SallesJouees, Is.EqualTo(lieuDEssai.Series[s].SallesJouees), "la série " + (s + 1) + " du lieu " + lieu.Nom + " ne joue pas autant de salles que l'essai");
                    Assert.That(lieu.Series[s].Salles, Has.All.StartsWith(string.Format(prefixes[l], s + 1)), "la série " + (s + 1) + " du lieu " + lieu.Nom + " nomme une salle d'une autre série");
                }
                Assert.That(lieu.NombreDeSalles, Is.EqualTo(12), "le lieu " + lieu.Nom + " ne joue pas douze salles");
                Assert.That(lieu.Series.SelectMany(s => s.Salles), Is.EquivalentTo(nomme[l]), "le lieu " + lieu.Nom + " ne nomme pas chacune de ses salles livrées une fois");
            }
            var fonderie = jeu.Lieux[0];
            Assert.That(boss.fichier.name, Is.EqualTo("BossDuJeu"));
            Assert.That(fonderie.Boss, Is.EqualTo(boss.fichier.name), "la fonderie ne nomme pas le boss du jeu par son fichier");
            Assert.That(essai.Lieux[0].Boss, Is.Not.Null, "la fonderie d'essai n'a pas de boss : le jeu n'a pas à en avoir");
            Assert.That(fonderie.Haltes, Is.EqualTo(3).And.EqualTo(essai.Lieux[0].Haltes), "la fonderie n'a pas trois haltes, la dernière avant le boss");
            Assert.That(SonneurTests.NOM_DU_FICHIER, Is.EqualTo(Path.GetFileNameWithoutExtension(SonneurTests.CHEMIN_DU_FICHIER)));
            Assert.That(jeu.Lieux[1].Boss, Is.EqualTo(SonneurTests.NOM_DU_FICHIER), "les Orgues ne nomment pas le sonneur par son fichier");
            Assert.That(essai.Lieux[1].Boss, Is.Not.Null, "les Orgues d'essai n'ont pas de boss : le jeu n'a pas à en avoir");
            Assert.That(jeu.Lieux[1].Haltes, Is.EqualTo(3).And.EqualTo(essai.Lieux[1].Haltes), "les Orgues n'ont pas trois haltes, la dernière avant le sonneur");
            LesChiffresSontCeuxDe(jeu, essai, "de l'essai");
            Assert.That(() => jeu.VerifierLeButin(Butin), Throws.Nothing, "la première ligne de butin ne paie pas mieux que le fichier d'objets du jeu");
        }

        // Le fichier de run du jeu, celui que le build embarque, n'a qu'un lieu : la fonderie du fichier complet, ses trois
        // séries (les mêmes salles, dans le même ordre, autant de salles jouées) et son boss, le boss du jeu nommé par son
        // fichier, après sa troisième halte, et sa première salle, `serie-1-salle-1`, celle qui ouvre toute run. Avec un seul
        // lieu, la borne ne se dresse pas. Le reste est celui du fichier
        // complet, donc de l'essai : les gains, les prix, la garde, les quatre contraintes et les trois lignes de butin. Sa
        // première ligne de butin paie mieux que le fichier d'objets du jeu.
        [Test]
        public void LeFichierDeRunDuJeuNAQueLaFonderieDuFichierComplet()
        {
            var jeu = run.Plan;
            Assert.That(jeu, Is.Not.Null, "le fichier de run du jeu est refusé : " + run.Refus);
            var surLeComplet = RunSansSonBoss(FichierComplet());
            surLeComplet.boss = boss;
            // Aucun fichier du joueur : la run ne lit pas celui de la machine.
            surLeComplet.UtiliserLeFichierDuJoueur(null);
            var complet = surLeComplet.Plan;
            Assert.That(complet, Is.Not.Null, "le fichier de run complet est refusé : " + surLeComplet.Refus);

            Assert.That(jeu.Lieux.Select(l => l.Nom), Is.EqualTo(new[] { FONDERIE }), "le fichier de run du jeu n'a pas pour seul lieu la fonderie");
            var fonderie = jeu.Lieux[0];
            var reference = complet.Lieux[0];
            Assert.That(reference.Nom, Is.EqualTo(FONDERIE), "le premier lieu du fichier complet n'est pas la fonderie : la comparaison ne prouve rien");
            Assert.That(fonderie.Series.Count, Is.EqualTo(reference.Series.Count).And.EqualTo(3), "la fonderie n'a pas les trois séries du fichier complet");
            for (int s = 0; s < fonderie.Series.Count; s++)
            {
                Assert.That(fonderie.Series[s].SallesJouees, Is.EqualTo(reference.Series[s].SallesJouees), "la série " + (s + 1) + " ne joue pas autant de salles que celle du fichier complet");
                Assert.That(fonderie.Series[s].Salles, Is.EqualTo(reference.Series[s].Salles), "la série " + (s + 1) + " ne nomme pas les salles du fichier complet, dans son ordre");
            }
            Assert.That(fonderie.NombreDeSalles, Is.EqualTo(12), "la fonderie ne joue pas douze salles");
            Assert.That(fonderie.Series.SelectMany(s => s.Salles), Is.EquivalentTo(NOMS_DES_SALLES), "la fonderie ne nomme pas chacune de ses salles livrées une fois");
            Assert.That(fonderie.Boss, Is.EqualTo(boss.fichier.name).And.EqualTo(reference.Boss), "la fonderie ne nomme pas le boss du jeu par son fichier");
            Assert.That(fonderie.Haltes, Is.EqualTo(3).And.EqualTo(reference.Haltes), "la fonderie n'a pas trois haltes, la dernière avant le boss");
            // La salle des pillards ouvre toute run, dans le jeu comme dans la fonderie du fichier complet.
            Assert.That(fonderie.PremiereSalle, Is.EqualTo("serie-1-salle-1").And.EqualTo(reference.PremiereSalle), "la run du jeu ne s'ouvre pas sur la salle des pillards");
            LesChiffresSontCeuxDe(jeu, complet, "du fichier complet");
            Assert.That(() => jeu.VerifierLeButin(Butin), Throws.Nothing, "la première ligne de butin ne paie pas mieux que le fichier d'objets du jeu");
        }

        // Les chiffres communs à tous les lieux de `plan` sont ceux de `reference` : les gains, la garde (un objet), les prix,
        // les quatre contraintes (nom, effet, valeur, dans l'ordre) et les poids des trois lignes de butin.
        static void LesChiffresSontCeuxDe(PlanDeRun plan, PlanDeRun reference, string de)
        {
            Assert.That(plan.GainParSalle, Is.EqualTo(reference.GainParSalle), "le gain par salle n'est pas celui " + de);
            Assert.That(plan.GainDuCuivre, Is.EqualTo(reference.GainDuCuivre), "le gain du cuivre n'est pas celui " + de);
            Assert.That(plan.Garde, Is.EqualTo(reference.Garde).And.EqualTo(1), "le fichier ne garde pas un objet comme celui " + de);
            foreach (Rarete rarete in Enum.GetValues(typeof(Rarete)))
                Assert.That(plan.Prix(rarete), Is.EqualTo(reference.Prix(rarete)), "le prix " + Butin.Nom(rarete) + " n'est pas celui " + de);
            Assert.That(plan.Contraintes.Count, Is.EqualTo(4), "le fichier ne déclare pas quatre contraintes");
            Assert.That(plan.Contraintes.Select(DireUneContrainte), Is.EqualTo(reference.Contraintes.Select(DireUneContrainte)),
                "les contraintes ne sont pas celles " + de + ", dans le même ordre, aux mêmes effets et aux mêmes valeurs");
            Assert.That(plan.LignesDuButin.Count, Is.EqualTo(3), "le fichier n'a pas trois lignes de butin");
            Assert.That(plan.LignesDuButin.Select(DireUneLigneDuButin), Is.EqualTo(reference.LignesDuButin.Select(DireUneLigneDuButin)),
                "les lignes de butin n'ont pas les poids de celui " + de);
        }

        // Le fichier de run complet, à deux lieux, gardé hors du build.
        static TextAsset FichierComplet()
        {
            var fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(CHEMIN_DE_LA_RUN_COMPLETE);
            Assert.That(fichier, Is.Not.Null, "le fichier de run complet n'est pas à " + CHEMIN_DE_LA_RUN_COMPLETE);
            return fichier;
        }

        // Une contrainte en mots : son nom, son effet et sa valeur, écrite avec un point.
        static string DireUneContrainte(Contrainte c) => c.Nom + " : " + Contrainte.NomDeLEffet(c.Effet) + " " + c.Valeur.ToString(System.Globalization.CultureInfo.InvariantCulture);

        // Une ligne de butin en mots : son nombre de contraintes et ses trois poids, dans l'ordre des raretés.
        static string DireUneLigneDuButin(LigneDuButin l) => l.Contraintes + " : " + string.Join(" / ", l.Poids);

        const string TITRE_DE_LA_RUN = "## La run";
        const string TITRE_DU_FICHIER_DE_RUN_DU_JEU = "### Le fichier de run du jeu";

        // Le tableau des contraintes et celui du meilleur butin, sous « Le fichier de run du jeu » de docs/REGLES.md, disent
        // exactement le fichier de run du jeu : une ligne `contrainte <nom>` par contrainte, dans son ordre, avec son effet
        // et sa valeur ; une ligne `butin <n>` par ligne de butin, avec ses trois poids. Une ligne qui manque, de trop ou qui
        // dit autre chose est vue.
        [Test]
        public void LeTableauDesContraintesDuJeuEstEgalAuFichier()
        {
            var jeu = run.Plan;
            Assert.That(jeu, Is.Not.Null, "le fichier de run du jeu est refusé : " + run.Refus);
            string chemin = Path.Combine(Application.dataPath, "..", "..", "docs", "REGLES.md");
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = ReglesDuHerosTests.Section(File.ReadAllText(chemin), TITRE_DE_LA_RUN);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DE_LA_RUN + " »");
            string sousSection = ReglesDuHerosTests.SousSection(section, TITRE_DU_FICHIER_DE_RUN_DU_JEU);
            Assert.That(sousSection, Is.Not.Null, "la section « La run » n'a pas de sous-section « " + TITRE_DU_FICHIER_DE_RUN_DU_JEU + " »");

            var contraintes = new List<string>();
            var lignesDuButin = new List<string>();
            foreach (var ligne in sousSection.Split('\n'))
            {
                string brute = ligne.Trim();
                if (!brute.StartsWith("|")) continue;
                var colonnes = brute.Trim('|').Split('|').Select(c => c.Trim().Trim('`')).ToArray();
                if (colonnes[0].StartsWith(PlanDeRun.CleContrainte + " ") && colonnes.Length == 3)
                    contraintes.Add(colonnes[0].Substring(PlanDeRun.CleContrainte.Length + 1) + " : " + colonnes[1].Trim('`') + " " + colonnes[2].Replace(',', '.'));
                else if (colonnes[0].StartsWith(PlanDeRun.CleButin + " ") && colonnes.Length == 4)
                    lignesDuButin.Add(colonnes[0].Substring(PlanDeRun.CleButin.Length + 1) + " : " + string.Join(" / ", colonnes.Skip(1)));
            }
            Assert.That(contraintes, Is.Not.Empty, "aucune ligne de contrainte dans le tableau : le contrôle ne prouve rien");
            Assert.That(contraintes, Is.EqualTo(jeu.Contraintes.Select(DireUneContrainte)), "le tableau des contraintes de docs/REGLES.md dit autre chose que le fichier de run du jeu");
            Assert.That(lignesDuButin, Is.Not.Empty, "aucune ligne de butin dans le tableau : le contrôle ne prouve rien");
            Assert.That(lignesDuButin, Is.EqualTo(jeu.LignesDuButin.Select(DireUneLigneDuButin)), "le tableau du meilleur butin de docs/REGLES.md dit autre chose que le fichier de run du jeu");
        }

        // Le fichier de run du jeu nomme un boss par lieu : une run qui ne relie aucun boss, ou un premier boss dont le
        // fichier porte un autre nom, le refuse et le dit au journal, en nommant le boss qui manque : elle ne mènera jamais à
        // une porte que la scène ne sait pas jouer.
        [TestCase(false, TestName = "LeFichierDeRunDuJeuEstRefuseSansBossRelie")]
        [TestCase(true, TestName = "LeFichierDeRunDuJeuEstRefuseAvecUnBossDUnAutreNom")]
        public void LeFichierDeRunDuJeuEstRefuseSansLeBossQuIlNomme(bool bossDUnAutreNom)
        {
            var seule = RunSansSonBoss();
            if (bossDUnAutreNom)
            {
                // Le premier boss sous un fichier d'un autre nom : il se joue, mais n'est pas celui que la run nomme.
                var autre = new TextAsset(boss.fichier.text) { name = "autre-boss" };
                aDetruire.Add(autre);
                seule.boss = BossSur(autre, boss.autresBoss);
                Assert.That(seule.boss.Preparer(), Is.True, "le boss d'un autre nom ne se joue pas : le test ne prouve rien");
            }
            LogAssert.Expect(LogType.Error, new Regex("^RUN : .*boss"));
            Assert.That(seule.Plan, Is.Null, "le fichier de run du jeu est accepté sans le boss qu'il nomme");
            Assert.That(seule.Refus, Does.Contain("BossDuJeu"), "le refus ne dit pas quel boss manque");
        }

        // Rouge d'abord : la scène relie le premier boss mais pas le sonneur. Le premier boss se joue, et la fonderie est
        // jouable ; les Orgues mènent à un boss que la scène ne relie pas : le fichier de run est refusé, au journal
        // (`RUN : …`), en nommant le lieu et son boss, et le héros dans le cercle ne lance rien. Le même fichier avec le
        // sonneur relié est accepté. Les Orgues sont gelées hors du build : le refus se juge sur le fichier complet gardé.
        [Test]
        public void UnLieuDontLeBossNEstPasRelieEstRefuse()
        {
            var seule = RunSansSonBoss(FichierComplet());
            seule.boss = BossSur(boss.fichier, null);
            Assert.That(seule.boss.Preparer(), Is.True, "le premier boss ne se joue pas : le test ne prouve rien");
            Assert.That(seule.boss.SeJoue(SonneurTests.NOM_DU_FICHIER), Is.False, "le sonneur se joue sans être relié");
            LogAssert.Expect(LogType.Error, new Regex("^RUN : .*« " + ORGUES + " ».*« " + SonneurTests.NOM_DU_FICHIER + " »"));
            Assert.That(seule.Plan, Is.Null, "le fichier de run complet est accepté sans le boss des Orgues");
            Assert.That(seule.Refus, Does.Contain(ORGUES).And.Contain(SonneurTests.NOM_DU_FICHIER), "le refus ne dit ni le lieu ni son boss");

            var reliee = RunSansSonBoss(FichierComplet());
            reliee.boss = BossSur(boss.fichier, boss.autresBoss);
            Assert.That(reliee.Plan, Is.Not.Null, "le fichier de run complet est refusé avec ses deux boss : " + reliee.Refus);
        }

        // Une run neuve sur `fichier` (le fichier de run du jeu quand il est nul), reliée à la scène de l'essai, sans boss : à
        // qui l'essaie de lui en donner un. Elle ne prend la main ni sur la salle ni sur le cercle du boss.
        ControleDeLaRun RunSansSonBoss(TextAsset fichier = null)
        {
            var seule = Poser(new GameObject("Run sans son boss")).AddComponent<ControleDeLaRun>();
            seule.fichier = fichier != null ? fichier : run.fichier;
            seule.salles = run.salles;
            seule.lieux = run.lieux;
            seule.salle = salle;
            seule.heros = controle;
            seule.horloge = horloge;
            seule.equipement = equipement;
            return seule;
        }

        // Un contrôle du boss neuf, relié comme celui de l'essai, dont le premier boss est lu dans `premier` et les autres
        // lieux reliés par `autres` ; il n'est relié à aucune run.
        ControleDuBoss BossSur(TextAsset premier, BossDUnLieu[] autres)
        {
            var neuf = Poser(new GameObject("Boss d'essai sur d'autres fichiers")).AddComponent<ControleDuBoss>();
            neuf.catalogue = boss.catalogue;
            neuf.fichier = premier;
            neuf.morceau = boss.morceau;
            neuf.autresBoss = autres;
            neuf.heros = controle;
            neuf.horloge = horloge;
            neuf.salle = salle;
            neuf.cercle = boss.cercle;
            neuf.arrivee = boss.arrivee;
            return neuf;
        }

        // Un fichier sans série, ou qui nomme une salle qu'aucun fichier ne porte, est refusé et dit au journal : le héros
        // dans le cercle ne lance rien, et rien n'entre.
        [TestCase("gain salle 10\ngain cuivre 30\nprix commun 20\nprix rare 45\nprix legendaire 90\n", TestName = "UnFichierDeRunSansSalleEstRefuse")]
        [TestCase("serie 1 : salle-sans-fichier\ngain salle 10\ngain cuivre 30\nprix commun 20\nprix rare 45\nprix legendaire 90\n", TestName = "UneSalleQuAucunFichierNePorteEstRefusee")]
        public void UnFichierDeRunRefuseNeLancePasLaRun(string texte)
        {
            var faux = new TextAsset(texte);
            aDetruire.Add(faux);
            // Une run lit son fichier une seule fois, et celle de l'essai a lu le sien dès la première image (le cercle du
            // boss demande son plan) : une run neuve, reliée comme elle à la scène, lit le fichier faux.
            run = RunSur(faux);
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

        // Une run sur `fichier`, reliée à la salle, au héros, au morceau, à l'équipement, au seuil et au boss de l'essai, qui
        // prend la main sur la salle et sur le cercle du boss à la place de la run de l'essai.
        ControleDeLaRun RunSur(TextAsset fichier)
        {
            var neuve = Poser(new GameObject("Run d'essai sur un autre fichier")).AddComponent<ControleDeLaRun>();
            neuve.fichier = fichier;
            neuve.salles = run.salles;
            neuve.lieux = run.lieux;
            neuve.salle = salle;
            neuve.heros = controle;
            neuve.horloge = horloge;
            neuve.equipement = equipement;
            neuve.seuil = seuil;
            neuve.reglages = reglagesDeLaRun;
            neuve.boss = boss;
            boss.run = neuve;
            neuve.Brancher();
            return neuve;
        }

        // ------------------------------- la run entière

        // Rouge d'abord : la run jouée traverse ses douze salles et ses trois haltes dans l'ordre que le cœur tire pour la
        // graine lue à l'entrée dans le cercle, chaque salle jouant les ennemis de son fichier, puis le boss, et finit à sa
        // chute. Chaque salle nettoyée donne ce que promettait la porte prise, ses portes sont celles du cœur, et le récit
        // est le sien. Chacune des onze salles ouvertes par un passage s'ouvre au plus noir, sur le temps qui suit, et fait
        // partir sa première vague à l'ouverture plus son délai, comme par le cercle. Le héros, entamé avant chaque halte, y
        // entre la vie pleine, et achète à chaque étal, au dernier aussi.
        // Seule la troisième halte a la porte « boss », et rien qu'elle ; elle engage le boss, dont les quatre parts sont
        // vidées, et l'écran de fin ne s'ouvre qu'à sa chute.
        [Test]
        public void LaRunDuJeuTraverseSesDouzeSallesSesTroisHaltesLeBossPuisFinit()
        {
            Assert.That(run.Plan, Is.Not.Null, "le fichier de run du jeu est refusé : " + run.Refus);
            Assert.That(run.Partie, Is.False, "la run part avant que le héros entre dans le cercle");
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            double entree = atteint;
            double instantDeLEntree = source.TempsDsp;
            ulong graine = (ulong)horloge.EchantillonsDeTousLesMorceaux;
            Assert.That(run.Partie, Is.True);
            Assert.That(run.Run.Graine, Is.EqualTo(graine), "la graine n'est pas le nombre d'échantillons joués à l'entrée dans le cercle");
            Assert.That(salle.TempsDOuverture, Is.EqualTo(OuvertureApres(entree)), "la première salle ne s'ouvre pas sur le temps qui suit l'entrée");

            var reference = new Run(PlanDeRun.Lire(run.fichier.text), Butin, graine);
            var attendues = new List<string>();
            for (int s = 0; s < reference.SallesTirees.Count; s++)
            {
                attendues.AddRange(reference.SallesTirees[s]);
                attendues.Add(HALTE);
            }
            attendues.Add(BOSS);
            Assert.That(attendues.Count(n => n != HALTE && n != BOSS), Is.EqualTo(12));
            Assert.That(attendues.Count(n => n == HALTE), Is.EqualTo(3));

            // La première vague de chaque salle ouverte par un passage part au temps de l'ouverture plus son délai, comme par
            // le cercle : le répit que `DouzeSalles` et `PremierCoupTests` prouvent depuis l'ouverture tient donc après une porte.
            long premiereAttendue = -1;
            string ouDeLaPremiere = null;
            int ouvertesParUnPassage = 0, premieresVues = 0;
            var premieresFausses = new List<string>();
            salle.UneVagueEstPartie += depart =>
            {
                if (premiereAttendue < 0 || depart.Indice != 0) return;
                if (depart.Temps != premiereAttendue) premieresFausses.Add(ouDeLaPremiere + " : la première vague part au temps " + depart.Temps + ", et non " + premiereAttendue);
                premieresVues++;
                premiereAttendue = -1;
            };

            var jouees = new List<string>();
            int choix = 0;
            bool cuivrePris = false, objetPris = false, secondePrise = false;
            int achats = 0, achatsAuDernierEtal = 0, partsVidees = 0;
            while (reference.Etat != EtatDeRun.Finie)
            {
                if (reference.Etat == EtatDeRun.AuBoss)
                {
                    Assert.That(run.AuBoss, Is.True, "la porte du boss ne mène pas la run au boss");
                    Assert.That(boss.Engage, Is.True, "la porte du boss n'engage pas le boss");
                    Assert.That(salle.EnHalte, Is.False, "la salle reste une halte face au boss");
                    Assert.That(salle.EnnemisVivants, Is.EqualTo(0), "un ennemi entre face au boss");
                    Assert.That(porte.Ouverte || secondePorte.Ouverte, Is.False, "une porte reste ouverte face au boss");
                    jouees.Add(BOSS);
                    partsVidees = BattreLeBoss(() =>
                    {
                        Assert.That(run.Finie, Is.False, "la run finit avant la chute du boss");
                        Assert.That(fin.Ouvert, Is.False, "l'écran de fin s'ouvre avant la chute du boss");
                    });
                    reference.VaincreLeBoss();
                    break;
                }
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
                    Assert.That(controle.PointsDeVie, Is.EqualTo(reglages.pointsDeVie), "le héros n'entre pas la vie pleine dans la halte, " + ou);
                    bool dernier = reference.Serie == reference.SallesTirees.Count - 1;
                    if (dernier)
                    {
                        // Le dernier étal se paie avec le cuivre de la dernière série. Si l'échantillon n'en a pas assez pour
                        // l'objet le moins cher, la même somme entre dans les deux bourses : l'achat se prouve quand même.
                        var etal = reference.Etal;
                        var prix = etal.Butin.Emplacements.Where(e => etal.AVendre(e) != null).Select(e => etal.Prix(e)).ToList();
                        Assert.That(prix, Is.Not.Empty, "le dernier étal est vide : le test ne prouve rien");
                        int manque = prix.Min() - run.Cuivre;
                        if (manque > 0)
                        {
                            run.Run.Bourse.Ajouter(manque);
                            reference.Bourse.Ajouter(manque);
                        }
                    }
                    int faits = AcheterALEtal(reference, ou);
                    achats += faits;
                    if (dernier) achatsAuDernierEtal = faits;
                }
                LesPortesSontCellesDe(reference, ou);
                bool troisiemeHalte = reference.Etat == EtatDeRun.ALaHalte && reference.Serie == reference.SallesTirees.Count - 1;
                Assert.That(reference.Portes.Any(p => p.Destination == DestinationDePorte.Boss), Is.EqualTo(troisiemeHalte),
                    "la porte « boss » s'ouvre ailleurs qu'à la troisième halte, ou pas à elle, " + ou);
                if (troisiemeHalte) Assert.That(reference.Portes, Is.EqualTo(new[] { PorteDeRun.VersLeBoss }), "la troisième halte ouvre une autre porte que celle du boss");
                Assert.That(reference.Portes.Any(p => p.Destination == DestinationDePorte.Fin), Is.False, "une porte mène à la fin sans passer par le boss, " + ou);
                // Le héros est entamé avant d'entrer dans une halte : c'est elle qui doit lui rendre sa vie.
                if (reference.Portes.Any(p => p.Destination == DestinationDePorte.Halte))
                {
                    controle.Recevoir(1);
                    Assert.That(controle.PointsDeVie, Is.LessThan(reglages.pointsDeVie), "le héros n'est pas entamé avant la halte : le test ne prouve rien");
                }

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
                Assert.That(run.Finie, Is.False, "la run finit à une porte, avant le boss, après " + ou);
                Assert.That(controle.transform.position, Is.EqualTo(run.PlaceDeDepart), "la porte franchie ne pose pas le héros à sa place de départ, après " + ou);
                if (reference.Etat == EtatDeRun.EnSalle)
                {
                    Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat), "la salle suivante ne s'ouvre pas au plus noir du passage, après " + ou);
                    Assert.That(salle.TempsDOuverture, Is.EqualTo(OuvertureApres(atteint)), "la salle suivante ne s'ouvre pas sur le temps qui suit, après " + ou);
                    Assert.That(salle.Cercle.enabled, Is.False, "la salle suivante montre le cercle de départ, après " + ou);
                    Assert.That(salle.Donnees.Vagues[0].TempsApres, Is.GreaterThan(0), "la première vague n'attend aucun temps : le test ne prouve rien, après " + ou);
                    premiereAttendue = salle.TempsDOuverture + salle.Donnees.Vagues[0].TempsApres;
                    ouDeLaPremiere = "la salle " + run.NumeroDeLaSalle + " (" + salle.fichier.name + "), après " + ou;
                    ouvertesParUnPassage++;
                }
            }
            Assert.That(ouvertesParUnPassage, Is.EqualTo(11), "onze salles ne s'ouvrent pas par un passage : la première par le cercle, les autres par une porte");
            Assert.That(premieresVues, Is.EqualTo(ouvertesParUnPassage), "la première vague d'une salle ouverte par un passage n'est pas partie");
            Assert.That(premieresFausses, Is.Empty, "une salle ouverte par un passage fait partir sa première vague hors de son délai :\n" + string.Join("\n", premieresFausses));

            Assert.That(run.Finie, Is.True, "la chute du boss ne finit pas la run");
            Assert.That(partsVidees, Is.EqualTo(boss.Plan.Phases.Count).And.EqualTo(4), "le boss ne tombe pas après ses quatre parts");
            Assert.That(salle.PointsAReperer, Is.Empty, "sous l'écran de fin, une porte ou le boss est encore repéré au bord de l'écran");
            Assert.That(jouees, Is.EqualTo(attendues), "la run ne traverse pas les salles, les haltes et le boss dans l'ordre du cœur");
            Assert.That(run.Run.Recit.Boss, Is.EqualTo(boss.fichier.name), "le récit de la run ne dit pas le boss affronté");
            Assert.That(run.Run.Recit.Lignes(), Is.EqualTo(reference.Recit.Lignes()), "le récit de la run n'est pas celui du cœur");
            Assert.That(cuivrePris && objetPris && secondePrise, Is.True,
                "l'échantillon n'a pas pris une porte « cuivre », une porte « objet » et la seconde porte : il ne prouve rien");
            Assert.That(achats, Is.GreaterThan(0), "l'échantillon n'a rien acheté à l'étal : il ne prouve rien");
            Assert.That(achatsAuDernierEtal, Is.GreaterThan(0), "rien n'est acheté au dernier étal, avant le boss");
            Assert.That(run.Run.Recit.Haltes.Count, Is.EqualTo(3), "le récit de la run ne garde pas ses trois haltes");
            Assert.That(run.Run.Recit.Haltes.Sum(h => h.Operations.Count(o => o.Nature == NatureDOperation.Achat)), Is.EqualTo(achats), "le récit de la run ne garde pas les achats faits à l'étal");
            Assert.That(fin.Ouvert, Is.True, "la chute du boss n'ouvre pas l'écran de fin");
            Assert.That(fin.AuBoss, Is.False, "l'écran de fin de la run s'ouvre comme celui du boss seul");
            Assert.That(run.Departs, Is.EqualTo(1));

            // La durée s'arrête à la chute du boss : celle de l'horloge audio, de l'entrée dans le cercle à la chute, sans le
            // délai du départ du morceau du boss, où rien ne joue.
            double duree = run.Duree;
            double attendue = source.TempsDsp - instantDeLEntree - temps.delaiDuDepart;
            Assert.That(duree, Is.EqualTo(attendue).Within(DureeDUnTemps), "la durée de la run n'est pas celle de l'horloge audio");
            Jouer(atteint + PAS, atteint + 8);
            Assert.That(run.Duree, Is.EqualTo(duree), "la durée de la run court encore après sa fin");
        }

        // ------------------------------- le boss au bout de la run

        // Rouge d'abord : à la porte du boss, le héros garde sa vie, la charge de son ultime, la valeur de son combo, son
        // intensité, ce qu'il porte (dont un objet acheté au dernier étal) et sa bourse, et il est posé à sa place de départ.
        // Le morceau change pour celui du boss, dont le plan part sur les couches que l'ancien voulait, la salle ferme ses
        // portes et garde son cercle retiré, l'étal se retire, le boss est engagé, et le bandeau dit « Halte », puis « Boss ».
        // Jusqu'à la première phase, rien de ce que le héros porte ne bouge, et le morceau suit l'intensité.
        [Test]
        public void LaPorteDuBossGardeLaVieLUltimeLeComboLEquipementEtLaBourseEtChangeDeMorceau()
        {
            var bandeau = Poser(new GameObject("Bandeau d'essai")).AddComponent<BandeauDeLArene>();
            bandeau.heros = controle;
            bandeau.salle = salle;
            bandeau.run = run;
            bandeau.boss = boss;
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            JouerJusquALaHalteDuBoss(ou =>
            {
                // Sur le seuil de la douzième salle, le combo monte et l'ultime se charge : la halte ne les fait pas fondre. Le
                // combo monte plus haut que ce qu'un coup lui retire : le héros sera entamé à la halte, et il en restera.
                if (run.EnHalte || run.NumeroDeLaSalle != run.NombreDeSalles) return;
                int gestes = couches.chuteSurUnCoup + GESTES;
                long premier = (long)Math.Ceiling(atteint) + 1;
                GestesJustes(gestes, premier);
                Image(premier + gestes - 0.5);
            });
            bandeau.Actualiser();
            Assert.That(bandeau.Phrase, Is.EqualTo(BandeauDeLArene.PHRASE_DE_LA_HALTE), "à la troisième halte, le bandeau ne dit pas « Halte »");
            Assert.That(run.Run.Portes, Is.EqualTo(new[] { PorteDeRun.VersLeBoss }), "la troisième halte n'a pas pour seule porte celle du boss");
            Assert.That(marchand.Pose, Is.True, "le dernier étal ne se montre pas");
            // Le héros achète à ce dernier étal le premier objet, la bourse complétée s'il le faut pour qu'il lui reste du cuivre.
            string achete = marchand.Emplacements[0];
            int prix = marchand.PrixDe(achete);
            if (run.Cuivre <= prix) run.Run.Bourse.Ajouter(prix + 1 - run.Cuivre);
            AllerA(achete);
            Assert.That(marchand.Echanger(), Is.True, "l'achat au dernier étal n'a pas lieu : le test ne prouve rien");
            Image(atteint + PAS);
            controle.Recevoir(1);
            // L'intensité du combat ouvre au moins la deuxième couche : le morceau du boss doit partir dessus.
            MonterLIntensiteJusquALaCouche(1);

            int vie = controle.PointsDeVie;
            int ultime = controle.Automate.ChargeDeLUltime;
            int valeur = combo.Valeur;
            int intensite = combo.Intensite.Valeur;
            int voulues = horloge.PlanDesCouches.CouchesVoulues;
            int cuivre = run.Cuivre;
            var porteAvant = equipement.Equipement.Portes.ToList();
            int numero = horloge.NumeroDuMorceau;
            Assert.That(vie, Is.LessThan(reglages.pointsDeVie), "le héros a toute sa vie : le test ne prouve rien");
            Assert.That(ultime, Is.GreaterThan(0), "l'ultime est vide : le test ne prouve rien");
            Assert.That(valeur, Is.GreaterThan(0), "le combo est nul : le test ne prouve rien");
            Assert.That(cuivre, Is.GreaterThan(0), "la bourse est vide : le test ne prouve rien");
            Assert.That(porteAvant, Is.Not.Empty, "le héros ne porte rien : le test ne prouve rien");
            Assert.That(intensite, Is.GreaterThan(0), "l'intensité est nulle : le test ne prouve rien");
            Assert.That(voulues, Is.GreaterThan(1), "le morceau ne veut que sa première couche : le test ne prouve rien");
            Assert.That(horloge.ReglagesEnSections, Is.Null, "le morceau du boss joue avant sa porte");

            Franchir(0);
            Assert.That(run.AuBoss, Is.True, "la porte du boss ne mène pas la run au boss");
            Assert.That(boss.Engage, Is.True, "la porte du boss n'engage pas le boss");
            Assert.That(boss.Entrees, Is.EqualTo(1));
            Assert.That(horloge.NumeroDuMorceau, Is.EqualTo(numero + 1), "le morceau ne change pas à la porte du boss");
            Assert.That(horloge.ReglagesEnSections, Is.SameAs(morceauDuBoss), "le morceau qui part n'est pas celui du boss");
            Assert.That(controle.transform.position, Is.EqualTo(run.PlaceDeDepart), "la porte du boss ne pose pas le héros à sa place de départ");
            Assert.That(controle.PointsDeVie, Is.EqualTo(vie), "la porte du boss change la vie");
            Assert.That(controle.Automate.ChargeDeLUltime, Is.EqualTo(ultime), "la porte du boss vide l'ultime");
            Assert.That(combo.Valeur, Is.EqualTo(valeur), "la porte du boss change le combo");
            Assert.That(combo.Intensite.Valeur, Is.EqualTo(intensite), "la porte du boss change l'intensité");
            Assert.That(horloge.PlanDesCouches.CouchesVoulues, Is.EqualTo(voulues), "le plan du morceau du boss ne part pas sur les couches voulues de l'ancien");
            Assert.That(equipement.Equipement.Portes, Is.EqualTo(porteAvant), "la porte du boss fait perdre l'équipement");
            Assert.That(run.Cuivre, Is.EqualTo(cuivre), "la porte du boss change la bourse");
            Assert.That(relance.Relances, Is.EqualTo(0), "la porte du boss relance");
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Attente), "la salle n'est pas remise face au boss");
            Assert.That(salle.EnHalte, Is.False, "la salle reste une halte face au boss");
            Assert.That(salle.CercleRetire, Is.True, "le cercle de départ n'est pas retiré face au boss");
            Assert.That(salle.Cercle.enabled, Is.False, "le cercle de départ se voit face au boss");
            Assert.That(porte.Ouverte || secondePorte.Ouverte, Is.False, "une porte reste ouverte face au boss");
            Assert.That(salle.PointsAReperer.Contains(porte.transform) || salle.PointsAReperer.Contains(secondePorte.transform), Is.False,
                "une porte est encore repérée au bord de l'écran face au boss");
            Assert.That(salle.PointsAReperer.Contains(boss.Corps.transform), Is.True, "le boss n'est pas repéré au bord de l'écran");
            Assert.That(boss.RenduDuCercle == null || !boss.RenduDuCercle.enabled, Is.True, "le cercle du boss se voit pendant la run");
            Assert.That(marchand.Pose, Is.False, "l'étal reste face au boss");
            Assert.That(mots.Mots, Is.Empty, "un mot de porte se montre face au boss");
            bandeau.Actualiser();
            Assert.That(bandeau.Phrase, Is.EqualTo(BandeauDeLArene.PHRASE_DU_BOSS), "face au boss de la run, le bandeau ne dit pas « Boss »");

            for (int images = 0; boss.Combat.Phase < 0; images++)
            {
                Assert.That(images, Is.LessThan(TEMPS_MAX_PAR_SALLE / PAS), "le boss n'entre pas dans sa première phase");
                Image(atteint + PAS);
            }
            var plan = horloge.PlanDesCouches;
            Assert.That(plan.CouchesVoulues, Is.EqualTo(Math.Min(combo.CouchesOuvertes, plan.NombreDeCouches)), "le morceau du boss ne suit pas l'intensité du combat");
            Assert.That(equipement.Equipement.Portes, Is.EqualTo(porteAvant));
            Assert.That(run.Cuivre, Is.EqualTo(cuivre));
            Assert.That(controle.PointsDeVie, Is.EqualTo(vie));
            Assert.That(controle.Automate.ChargeDeLUltime, Is.EqualTo(ultime));
        }

        // Rouge d'abord : la durée de la run égale, à l'échantillon près, les échantillons joués moins ceux passés combat
        // suspendu, de part et d'autre du changement de morceau : une pause de quarante temps dans la première salle, une autre
        // face au boss, et entre les deux le délai du départ du morceau du boss, où rien ne joue. Les échantillons attendus se
        // comptent à part du jeu, sur les instants de l'horloge audio. Une mesure qui garderait ce délai, ou l'une des pauses,
        // s'en écarte de plus d'un échantillon.
        [Test]
        public void LaDureeDeLaRunEgaleLesEchantillonsJouesPausesRetireesDePartEtDAutreDuChangementDeMorceau()
        {
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            double departDesSalles = horloge.Depart;
            double instantDuDepart = source.TempsDsp;
            Jouer(atteint + PAS, atteint + 4);
            var (debutDeLaPause, finDeLaPause) = Suspendre();
            JouerJusquALaHalteDuBoss();
            Franchir(0);
            Assert.That(run.AuBoss, Is.True, "la porte du boss ne mène pas la run au boss : le test ne prouve rien");
            Assert.That(horloge.ReglagesEnSections, Is.SameAs(morceauDuBoss));
            double instantDuChangement = source.TempsDsp;
            double departDuBoss = horloge.Depart;
            Assert.That(departDuBoss - instantDuChangement, Is.EqualTo(temps.delaiDuDepart).Within(1e-9), "le morceau du boss ne part pas délai du départ plus loin");

            // Face au boss, avant qu'il puisse frapper : deux temps de son morceau, la pause, puis un temps.
            for (int images = 0; !horloge.Commence || horloge.Horloge.TempsEnCours(horloge.EchantillonsJoues) < 2; images++)
            {
                Assert.That(images, Is.LessThan(100), "le morceau du boss ne commence pas");
                Image(atteint + PAS);
            }
            var (debutDeLaPauseAuBoss, finDeLaPauseAuBoss) = Suspendre();
            Jouer(atteint + PAS, atteint + 1);
            Assert.That(controle.Tombe, Is.False, "le héros est tombé : la durée ne se compte plus");
            Assert.That(run.AuBoss, Is.True);
            double instantDeLaFin = source.TempsDsp;

            long salles = Joues(instantDuChangement, departDesSalles) - Joues(instantDuDepart, departDesSalles);
            long pauseDesSalles = Joues(finDeLaPause, departDesSalles) - Joues(debutDeLaPause, departDesSalles);
            long duBoss = Joues(instantDeLaFin, departDuBoss);
            long pauseDuBoss = Joues(finDeLaPauseAuBoss, departDuBoss) - Joues(debutDeLaPauseAuBoss, departDuBoss);
            long attendus = salles - pauseDesSalles + duBoss - pauseDuBoss;
            TestContext.WriteLine("durée de la run " + run.EchantillonsDeLaRun + " échantillons ; attendus " + salles + " - " + pauseDesSalles + " + " + duBoss + " - " + pauseDuBoss);
            Assert.That(pauseDesSalles, Is.GreaterThan(0), "la pause des salles est vide : le test ne prouve rien");
            Assert.That(pauseDuBoss, Is.GreaterThan(0), "la pause face au boss est vide : le test ne prouve rien");
            Assert.That(duBoss - pauseDuBoss, Is.GreaterThan(0), "le morceau du boss n'a rien joué hors de la pause : le test ne prouve rien");
            Assert.That(run.EchantillonsDeLaRun, Is.EqualTo(attendus).Within(1), "la durée de la run n'égale pas les échantillons joués, pauses retirées");

            long delai = (long)Math.Round(temps.delaiDuDepart * FREQUENCE);
            Assert.That(Math.Abs(run.EchantillonsDeLaRun - (attendus + delai)), Is.GreaterThan(1), "une mesure qui garderait le délai du départ du morceau du boss ne s'en distingue pas");
            Assert.That(Math.Abs(run.EchantillonsDeLaRun - (attendus + pauseDesSalles)), Is.GreaterThan(1), "une mesure qui garderait la pause des salles ne s'en distingue pas");
            Assert.That(Math.Abs(run.EchantillonsDeLaRun - (attendus + pauseDuBoss)), Is.GreaterThan(1), "une mesure qui garderait la pause face au boss ne s'en distingue pas");
        }

        // Le combat suspendu (la pause ouverte) pendant quarante temps du morceau qui joue, puis repris. Rend l'instant de
        // l'horloge audio de la dernière image jouée avant la suspension, et celui de la dernière image jouée suspendue.
        (double debut, double fin) Suspendre()
        {
            double debut = source.TempsDsp;
            controle.SuspendreLeCombat(true);
            Jouer(atteint + PAS, atteint + TEMPS_DE_PAUSE);
            double fin = source.TempsDsp;
            controle.SuspendreLeCombat(false);
            return (debut, fin);
        }

        // Les échantillons qu'un morceau parti à l'instant `depart` de l'horloge audio a joués à l'instant `instant`.
        static long Joues(double instant, double depart) => Math.Max(0, (long)Math.Round((instant - depart) * FREQUENCE));

        // Rouge d'abord : le héros tombé face au boss, la run du cœur meurt (sa bourse et son équipement vidés, son récit le
        // dit) ; la relance vide la bourse et les cases, retire le boss, revient au morceau des salles et rend les deux cercles.
        // La run suivante part du cercle de la première salle, sur le morceau des salles.
        [Test]
        public void TomberAuBossVideLaBourseEtLesCasesEtLaRunSuivantePartSurLeMorceauDesSalles()
        {
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            ulong premiere = run.Run.Graine;
            JouerJusquALaHalteDuBoss();
            Franchir(0);
            Assert.That(run.AuBoss, Is.True, "la porte du boss ne mène pas la run au boss : le test ne prouve rien");
            Jouer(atteint + PAS, atteint + 4);
            Assert.That(boss.Engage, Is.True);
            Assert.That(run.Cuivre, Is.GreaterThan(0), "la bourse est vide : le test ne prouve rien");
            Assert.That(equipement.Equipement.Portes, Is.Not.Empty, "le héros ne porte rien : le test ne prouve rien");
            var garde = LePlusRare(equipement.Equipement.Portes);
            var coeur = run.Run;
            int numero = horloge.NumeroDuMorceau;

            controle.Recevoir(controle.PointsDeVie);
            Assert.That(controle.Tombe, Is.True);
            relance.Relancer();
            Assert.That(coeur.Etat, Is.EqualTo(EtatDeRun.Morte), "la run du cœur ne meurt pas au boss");
            Assert.That(coeur.Bourse.Cuivre, Is.EqualTo(0), "la run du cœur garde sa bourse après la chute au boss");
            Assert.That(coeur.Equipement.Portes, Is.Empty, "la run du cœur garde son équipement après la chute au boss");
            Assert.That(coeur.Recit.Fin, Is.EqualTo(FinDeRun.Morte), "le récit de la run ne dit pas la mort au boss");
            Assert.That(coeur.Recit.Boss, Is.EqualTo(boss.fichier.name), "le récit de la run ne dit pas le boss affronté");
            Assert.That(run.Partie, Is.False, "la chute au boss ne clôt pas la run");
            Assert.That(run.Cuivre, Is.EqualTo(0), "la chute au boss ne vide pas la bourse");
            Assert.That(coeur.Gardes, Is.EqualTo(new[] { garde }), "la run du cœur ne garde pas le plus rare des objets portés");
            SeulLeGardeEstPorte(garde, "après la chute au boss");
            Assert.That(boss.Combat, Is.Null, "le boss reste engagé après la relance");
            Assert.That(boss.Corps, Is.Null, "le corps du boss reste dans l'arène après la relance");
            Assert.That(horloge.ReglagesEnSections, Is.Null, "le morceau du boss joue encore après la relance");
            Assert.That(horloge.NumeroDuMorceau, Is.EqualTo(numero + 1), "la relance ne revient pas au morceau des salles");
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Attente));
            Assert.That(salle.CercleRetire, Is.False, "le cercle de départ reste retiré après la relance");
            Assert.That(salle.Cercle.enabled, Is.True, "la première salle ne montre pas son cercle");
            Assert.That(controle.Tombe, Is.False);
            Assert.That(controle.PointsDeVie, Is.EqualTo(reglages.pointsDeVie));
            Image(atteint + PAS);
            Assert.That(bourse.Ecrit, Is.EqualTo("0 cuivre"), "le compteur ne revient pas à zéro après la chute au boss");
            Assert.That(boss.RenduDuCercle != null && boss.RenduDuCercle.enabled, Is.True, "le cercle du boss ne se revoit pas après la relance");

            Jouer(atteint + PAS, atteint + 8);
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Attente), "la run repart seule après la chute au boss");
            Assert.That(run.Partie, Is.False);
            EntrerDansLeCercle(Math.Floor(atteint) + 1);
            Assert.That(run.Departs, Is.EqualTo(2));
            Assert.That(run.Run.Graine, Is.Not.EqualTo(premiere), "la run suivante reprend la graine de la morte");
            Assert.That(run.NumeroDeLaSalle, Is.EqualTo(1));
            Assert.That(salle.fichier.name, Is.EqualTo(run.Run.SallesTirees[0][0]), "la run suivante ne commence pas par sa première salle");
            Assert.That(horloge.ReglagesEnSections, Is.Null, "la run suivante ne part pas sur le morceau des salles");
            Assert.That(boss.Engage, Is.False);
        }

        // À la halte, le héros va devant chaque objet de l'étal, le moins cher d'abord, et fait le geste du bouton
        // d'équipement (`Echanger`, comme `EquiperAuSeuil` au seuil ; le vrai bouton est prouvé par `MarchandTests`) ; la
        // run du cœur menée à côté fait le même achat. L'achat a lieu si et seulement si la bourse couvre le prix du fichier,
        // et la bourse, l'équipement et l'étal restent ceux du cœur. Rend le nombre d'achats faits.
        int AcheterALEtal(Run reference, string ou)
        {
            var etal = reference.Etal;
            var attendus = etal.Butin.Emplacements.Where(e => etal.AVendre(e) != null).ToList();
            Assert.That(marchand.Pose, Is.True, "l'étal ne se montre pas, " + ou);
            Assert.That(marchand.Emplacements, Is.EqualTo(attendus), "l'étal ne montre pas les objets du cœur, " + ou);
            int achats = 0;
            foreach (var emplacement in attendus.OrderBy(e => etal.Prix(e)).ToList())
            {
                var objet = etal.AVendre(emplacement);
                int prix = etal.Prix(emplacement);
                Assert.That(prix, Is.EqualTo(run.Plan.Prix(objet.Rarete)), "le prix de l'étal n'est pas celui du fichier, " + ou);
                Assert.That(marchand.ObjetDe(emplacement), Is.SameAs(objet), "la place de « " + emplacement + " » ne montre pas l'objet du cœur, " + ou);
                bool peut = run.Cuivre >= prix;
                AllerA(emplacement);
                Assert.That(marchand.Echanger(), Is.EqualTo(peut), (peut ? "l'achat n'a pas lieu alors que la bourse le permet, " : "l'achat a lieu sans assez de cuivre, ") + ou);
                Assert.That(reference.Acheter(emplacement), Is.EqualTo(peut), "la run du cœur ne fait pas le même achat, " + ou);
                Assert.That(run.Cuivre, Is.EqualTo(reference.Bourse.Cuivre), "la bourse n'est pas celle du cœur après l'étal, " + ou);
                Assert.That(equipement.Equipement.Portes, Is.EqualTo(reference.Equipement.Portes), "l'équipement n'est pas celui du cœur après l'étal, " + ou);
                if (!peut) continue;
                Assert.That(equipement.Porte(emplacement), Is.SameAs(objet), "l'objet acheté n'est pas équipé, " + ou);
                achats++;
            }
            Image(atteint + PAS);
            return achats;
        }

        // Rouge d'abord : le héros achète à la halte, passe dans la cinquième salle et y tombe : la mort vide la bourse et les
        // cases, l'objet acheté compris, sauf l'objet gardé, le plus rare de ceux qu'il portait ; le compteur dit « 0 cuivre ».
        [Test]
        public void LaMortApresUnAchatVideLaBourseEtLesCases()
        {
            AllerJusquALaPorteDeLaHalte();
            EntrerDansLaHalte();
            Image(atteint + PAS);
            string emplacement = marchand.Emplacements.OrderBy(e => marchand.PrixDe(e)).First();
            var objet = run.Run.Etal.AVendre(emplacement);
            int prix = marchand.PrixDe(emplacement);
            // La bourse couvre le prix et garde du cuivre après l'achat : la mort a quelque chose à vider.
            if (run.Cuivre <= prix) run.Run.Bourse.Ajouter(prix + 1 - run.Cuivre);
            AllerA(emplacement);
            Assert.That(marchand.Echanger(), Is.True, "l'achat n'a pas lieu : le test ne prouve rien");
            Franchir(0);
            Image(atteint + PAS);
            Assert.That(run.NumeroDeLaSalle, Is.EqualTo(5), "la porte de la halte ne mène pas à la cinquième salle");
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat));
            Assert.That(equipement.Porte(emplacement), Is.SameAs(objet), "l'objet acheté n'est plus porté dans la salle suivante : le test ne prouve rien");
            Assert.That(run.Cuivre, Is.GreaterThan(0), "la bourse est vide : le test ne prouve rien");
            Assert.That(bourse.Ecrit, Is.EqualTo(run.Cuivre + " cuivre"));
            Assert.That(cases.Cases.Any(c => c.color != reglagesDuButin.couleurDUneCaseVide), Is.True, "aucune case n'est colorée : le test ne prouve rien");
            Assert.That(equipement.Equipement.Portes, Has.Count.GreaterThanOrEqualTo(2), "le héros porte moins de deux objets : la mort n'a rien à vider à côté de l'objet gardé");
            var garde = LePlusRare(equipement.Equipement.Portes);

            controle.Recevoir(controle.PointsDeVie);
            Assert.That(controle.Tombe, Is.True);
            relance.Relancer();
            Image(atteint + PAS);
            Assert.That(run.Partie, Is.False, "la mort ne clôt pas la run");
            Assert.That(run.Cuivre, Is.EqualTo(0), "la mort après un achat ne vide pas la bourse");
            Assert.That(bourse.Ecrit, Is.EqualTo("0 cuivre"), "le compteur ne revient pas à zéro après la mort");
            SeulLeGardeEstPorte(garde, "après la mort qui suit un achat");
            if (!ReferenceEquals(objet, garde)) Assert.That(equipement.Porte(emplacement), Is.Not.SameAs(objet), "l'objet acheté, qui n'est pas le plus rare, survit à la mort");
            Assert.That(marchand.Pose, Is.False, "l'étal reste après la mort");
        }

        // ------------------------------- la porte

        // La porte franchie garde la vie, la charge de l'ultime, le combo, l'intensité, l'équipement et la bourse ; la salle
        // suivante s'ouvre au plus noir du passage, sur le temps qui suit, sans cercle, le héros à sa place de départ.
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
            // L'intensité montée juste avant la porte : son délai de retombée court encore quand le héros la franchit.
            MonterLIntensiteJusquALaCouche(1);

            int vie = controle.PointsDeVie;
            int ultime = controle.Automate.ChargeDeLUltime;
            int valeur = combo.Valeur;
            int intensite = combo.Intensite.Valeur;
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
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat), "la salle suivante ne s'ouvre pas au plus noir du passage");
            Assert.That(salle.TempsDOuverture, Is.EqualTo(OuvertureApres(atteint)), "la salle suivante ne s'ouvre pas sur le temps qui suit");
            Assert.That(salle.Cercle.enabled, Is.False, "la salle suivante montre le cercle");
            Assert.That(controle.transform.position, Is.EqualTo(run.PlaceDeDepart), "le héros n'est pas à sa place de départ");
            Assert.That(controle.PointsDeVie, Is.EqualTo(vie), "la porte franchie rend la vie");
            Assert.That(controle.Automate.ChargeDeLUltime, Is.EqualTo(ultime), "la porte franchie vide l'ultime");
            Assert.That(combo.Valeur, Is.EqualTo(valeur), "la porte franchie remet le combo à zéro");
            Assert.That(combo.Intensite.Valeur, Is.EqualTo(intensite), "la porte franchie change l'intensité");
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

        // La mort ramène à la première salle en attente, cercle visible, la bourse vide et les cases aussi, sauf celle de
        // l'objet gardé, le héros relevé à sa place ; rien ne repart seul, et la run suivante part du cercle sur une graine
        // neuve, en portant l'objet gardé.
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
            var garde = LePlusRare(equipement.Equipement.Portes);

            controle.Recevoir(controle.PointsDeVie);
            Assert.That(controle.Tombe, Is.True);
            relance.Relancer();
            Assert.That(run.Partie, Is.False, "la mort ne clôt pas la run");
            Assert.That(run.NumeroDeLaSalle, Is.EqualTo(1));
            Assert.That(run.Cuivre, Is.EqualTo(0), "la mort ne vide pas la bourse");
            SeulLeGardeEstPorte(garde, "après la mort");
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
            Assert.That(run.Run.EtatDeDepart.Gardes, Is.EqualTo(new[] { garde }), "la run suivante ne part pas de l'objet gardé");
            Assert.That(equipement.Equipement, Is.SameAs(run.Run.Equipement), "le héros ne porte pas l'équipement de la run suivante");
            Assert.That(equipement.Equipement.Portes, Is.EqualTo(new[] { garde }), "la run suivante ne part pas en portant l'objet gardé");
            Assert.That(run.Run.Graine, Is.EqualTo((ulong)horloge.EchantillonsDeTousLesMorceaux), "la run suivante ne part pas sur les échantillons joués à l'entrée");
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

        // ------------------------------- les mots des portes

        // Rouge d'abord : à chaque salle nettoyée et à chaque halte de la run entière, les mots sont exactement ceux des
        // portes que la run propose, dans l'ordre des portes (« halte » après la quatrième, la huitième et la douzième salle,
        // « boss » seul à la troisième halte, jamais « fin »), chacun sur une place qui tient à l'écran ; l'échantillon voit
        // du cuivre, un emplacement, la halte et le boss.
        [Test]
        public void LesMotsDisentExactementLaPromesseDeChaquePorteALaSalleNettoyeeEtALaHalte()
        {
            Assert.That(mots.Mots, Is.Empty, "un mot se montre avant la run");
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Assert.That(mots.Mots, Is.Empty, "un mot se montre au départ de la run");
            var vus = new HashSet<string>();
            bool haltes = false, versLeBoss = false;
            int passages = 0;
            JouerLaRunJusquALaFin(ou =>
            {
                passages++;
                var portes = run.Run.Portes;
                Assert.That(mots.Mots, Is.EqualTo(portes.Select(MotAttendu).ToList()), "les mots ne sont pas ceux des portes proposées, " + ou);
                Assert.That(mots.Places, Has.Count.EqualTo(portes.Count), "un mot n'a pas de place, " + ou);
                foreach (var place in mots.Places)
                {
                    Assert.That(place.xMin, Is.GreaterThanOrEqualTo(0f).And.LessThanOrEqualTo(LARGEUR_DE_L_ECRAN - place.width), "un mot sort de l'écran, " + ou);
                    Assert.That(place.yMin, Is.GreaterThanOrEqualTo(0f).And.LessThanOrEqualTo(HAUTEUR_DE_L_ECRAN - place.height), "un mot sort de l'écran, " + ou);
                    Assert.That(place.width, Is.EqualTo(reglagesDeLaRun.largeurDUnMot), "un mot n'a pas la largeur du réglage, " + ou);
                    Assert.That(place.height, Is.EqualTo(reglagesDeLaRun.hauteurDUnMot), "un mot n'a pas la hauteur du réglage, " + ou);
                }
                var ecrits = mots.Toile.GetComponentsInChildren<UnityEngine.UI.Text>(false).Select(x => x.text).ToList();
                Assert.That(ecrits, Is.EqualTo(portes.Select(MotAttendu).ToList()), "la toile n'écrit pas les mots des portes, " + ou);
                foreach (var porteProposee in portes) vus.Add(MotAttendu(porteProposee));
                if (portes.Any(p => p.Destination == DestinationDePorte.Halte))
                {
                    haltes = true;
                    Assert.That(run.NumeroDeLaSalle, Is.EqualTo(4).Or.EqualTo(8).Or.EqualTo(12), "une porte vers la halte ailleurs qu'après la quatrième salle d'une série, " + ou);
                    Assert.That(mots.Mots, Does.Contain("halte"), ou);
                }
                if (portes.Any(p => p.Destination == DestinationDePorte.Boss))
                {
                    versLeBoss = true;
                    Assert.That(run.EnHalte && run.NumeroDeLaSalle == 12, Is.True, "une porte vers le boss ailleurs qu'à la halte d'après la douzième salle, " + ou);
                    Assert.That(mots.Mots, Is.EqualTo(new[] { "boss" }), "la troisième halte ne dit pas « boss », seul, " + ou);
                }
                Assert.That(mots.Mots, Has.No.Member("fin"), "une porte dit « fin » : la run ne finit qu'au boss, " + ou);
            });
            Assert.That(passages, Is.EqualTo(15), "la run ne passe pas par douze salles et trois haltes");
            Assert.That(haltes && versLeBoss, Is.True, "l'échantillon n'a vu ni la porte de la halte ni celle du boss : il ne prouve rien");
            Assert.That(vus, Does.Contain("cuivre"), "l'échantillon n'a pas vu de porte « cuivre »");
            Assert.That(vus.Any(m => m == "arme" || m == "armure" || m == "talisman"), Is.True, "l'échantillon n'a vu aucun nom d'emplacement");
            Assert.That(mots.Mots, Is.Empty, "un mot reste montré une fois la run finie");
        }

        // Les mots se taisent tant que la salle n'est pas nettoyée, la pause ouverte, le héros tombé, la caméra tournée vers
        // l'arrière, et après la mort ; ils reviennent quand la cause cesse.
        [Test]
        public void LesMotsSeTaisentPendantLeCombatLaPauseLaChuteUneCameraTourneeAilleursEtApresLaMort()
        {
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Assert.That(mots.Mots, Is.Empty, "un mot se montre pendant le combat");
            Nettoyer();
            Assert.That(mots.Mots, Is.Not.Empty, "la salle nettoyée ne montre aucun mot : le test ne prouve rien");
            Assert.That(mots.Toile.enabled, Is.True);

            controle.CouperLesEntrees(true);
            mots.Actualiser(LARGEUR_DE_L_ECRAN, HAUTEUR_DE_L_ECRAN);
            Assert.That(mots.Mots, Is.Empty, "les mots restent sous la pause");
            Assert.That(mots.Toile.enabled, Is.False, "la toile des mots reste allumée sous la pause");
            controle.CouperLesEntrees(false);
            mots.Actualiser(LARGEUR_DE_L_ECRAN, HAUTEUR_DE_L_ECRAN);
            Assert.That(mots.Mots, Is.Not.Empty, "la pause refermée, les mots ne reviennent pas");

            var regard = vue.transform.rotation;
            vue.transform.rotation = Quaternion.LookRotation(-vue.transform.forward);
            mots.Actualiser(LARGEUR_DE_L_ECRAN, HAUTEUR_DE_L_ECRAN);
            Assert.That(mots.Mots, Is.Empty, "un mot se montre derrière la caméra");
            vue.transform.rotation = regard;
            mots.Actualiser(LARGEUR_DE_L_ECRAN, HAUTEUR_DE_L_ECRAN);
            Assert.That(mots.Mots, Is.Not.Empty);

            controle.Recevoir(controle.PointsDeVie);
            Assert.That(controle.Tombe, Is.True);
            mots.Actualiser(LARGEUR_DE_L_ECRAN, HAUTEUR_DE_L_ECRAN);
            Assert.That(mots.Mots, Is.Empty, "les mots restent sous l'écran de mort");
            relance.Relancer();
            Image(atteint + PAS);
            Assert.That(run.Partie, Is.False);
            Assert.That(mots.Mots, Is.Empty, "un mot reste après la mort");
        }

        // La toile des mots est fabriquée une fois, sous la pause et l'écran de mort, et ne reçoit aucune entrée.
        [Test]
        public void LaToileDesMotsNeRecoitAucuneEntreeEtPasseSousLaPauseEtLEcranDeMort()
        {
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Nettoyer();
            var toile = mots.Toile;
            Assert.That(toile, Is.Not.Null, "les mots n'ont pas de toile");
            Assert.That(toile.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
            Assert.That(toile.sortingOrder, Is.LessThan(EcranDuTemps.ORDRE_DE_LA_TOILE - 1), "la toile passe au-dessus de la pause ou de l'écran de mort");
            var textes = toile.GetComponentsInChildren<UnityEngine.UI.Text>(false);
            Assert.That(textes, Is.Not.Empty, "la toile n'a aucun texte montré : le contrôle ne prouve rien");
            Assert.That(toile.GetComponentsInChildren<UnityEngine.UI.Graphic>(true).Where(g => g.raycastTarget), Is.Empty, "un graphique de la toile reçoit les entrées");
            Assert.That(mots.GetComponentsInChildren<UnityEngine.UI.GraphicRaycaster>(true), Is.Empty, "la toile pose un GraphicRaycaster");
            Assert.That(mots.GetComponentsInChildren<UnityEngine.EventSystems.EventSystem>(true), Is.Empty, "les mots posent un EventSystem");
            Assert.That(textes, Has.All.Matches<UnityEngine.UI.Text>(x => x.fontSize == reglagesDeLaRun.tailleDuTexteDesMots && x.color == reglagesDeLaRun.couleurDesMots && x.alignment == TextAnchor.MiddleCenter),
                "un mot n'a pas la taille, la couleur ou l'alignement des réglages");
            var fonds = toile.GetComponentsInChildren<UnityEngine.UI.Image>(false);
            Assert.That(fonds, Has.Length.EqualTo(textes.Length), "un mot n'a pas son fond");
            Assert.That(fonds, Has.All.Matches<UnityEngine.UI.Image>(x => x.color == reglagesDeLaRun.couleurDuFondDesMots), "un fond n'a pas la couleur des réglages");
            mots.Actualiser(LARGEUR_DE_L_ECRAN, HAUTEUR_DE_L_ECRAN);
            Assert.That(mots.Toile, Is.SameAs(toile), "la toile est refabriquée");
        }

        // ------------------------------- l'écran de fin

        // L'écran de fin s'ouvre à l'image où le boss tombe et pas avant, ni à une porte ni pendant le combat ; il dit « Run
        // finie », douze salles et le meilleur combo, et son geste, après le délai, ramène la première salle en attente, les
        // cases et la bourse vides et le morceau des salles ; une nouvelle run part ensuite du cercle sur une graine neuve.
        [Test]
        public void LEcranDeFinSOuvreALaChuteDuBossEtSonGesteRameneLaPremiereSalleEnAttente()
        {
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            ulong premiere = run.Run.Graine;
            bool combote = false;
            int imagesDuCombat = 0;
            JouerLaRunJusquALaFin(ou =>
            {
                Assert.That(fin.Ouvert, Is.False, "l'écran de fin s'ouvre avant la chute du boss, " + ou);
                Assert.That(fin.Toile == null || !fin.Toile.gameObject.activeSelf, Is.True, "la toile de l'écran de fin se voit avant la chute du boss, " + ou);
                if (combote) return;
                combote = true;
                long premier = (long)Math.Ceiling(atteint) + 1;
                GestesJustes(GESTES, premier);
                Image(premier + GESTES - 0.5);
            }, () =>
            {
                imagesDuCombat++;
                Assert.That(fin.Ouvert, Is.False, "l'écran de fin s'ouvre pendant le combat du boss");
            });
            Assert.That(imagesDuCombat, Is.GreaterThan(0), "le combat du boss n'a duré aucune image : le test ne prouve rien");
            Assert.That(run.Finie, Is.True);
            Assert.That(boss.Vaincu, Is.True);
            Assert.That(fin.Ouvert, Is.True, "l'écran de fin ne s'ouvre pas à la chute du boss");
            Assert.That(fin.AuBoss, Is.False, "l'écran de fin de la run s'ouvre comme celui du boss seul");
            Assert.That(fin.Toile.gameObject.activeSelf, Is.True);
            Assert.That(fin.Titre.text, Is.EqualTo("Run finie"));
            Assert.That(run.Run.Recit.Salles.Count, Is.EqualTo(12), "le récit de la run n'a pas douze salles");
            Assert.That(fin.Salles.text, Is.EqualTo("Salles jouées : 12"));
            Assert.That(fin.BossVaincuDansLaRun, Is.True, "l'écran de fin ne lit pas le boss du récit de la run");
            Assert.That(fin.LigneDuBoss.text, Is.EqualTo("Boss vaincu"));
            Assert.That(fin.LigneDuBoss.gameObject.activeSelf, Is.True, "la ligne « Boss vaincu » ne se voit pas à la fin d'une run à boss");
            Assert.That(combo.Meilleur, Is.GreaterThan(0), "le combo n'est jamais monté : le test ne prouve rien");
            Assert.That(fin.MeilleurCombo, Is.EqualTo(combo.Meilleur));
            Assert.That(fin.Meilleur.text, Is.EqualTo("Meilleur combo : " + combo.Meilleur), "l'écran de fin ne dit pas le meilleur combo de la run");
            Assert.That(fin.Bouton.text, Is.EqualTo("» Repartir"));
            Assert.That(fin.Aide.text, Does.Contain("repartir").And.Contain("Espace").And.Contain("clic"));
            Assert.That(controle.CombatSuspendu, Is.True, "l'écran de fin ne suspend pas le combat");
            Assert.That(fin.Toile.sortingOrder, Is.LessThan(EcranDuTemps.ORDRE_DE_LA_TOILE).And.GreaterThan(0));
            Assert.That(fin.Panneau.color, Is.EqualTo(temps.couleurDuPanneau));
            Assert.That(fin.Voile.color, Is.EqualTo(temps.couleurDuFondDeLEcran));

            // Pas de geste avant le délai.
            fin.Avancer(0, true, true);
            fin.Avancer(reglages.delaiAvantLaRelance * 0.5f, true, true);
            Assert.That(relance.Relances, Is.EqualTo(0), "le geste repart avant le délai");
            Assert.That(fin.RelancePossible, Is.False);
            Assert.That(fin.Bouton.color, Is.EqualTo(temps.couleurDeLaFlecheEteinte));
            fin.Avancer(reglages.delaiAvantLaRelance, false, false);
            Assert.That(fin.RelancePossible, Is.True, "le délai passé, le geste n'est pas lu");
            Assert.That(fin.Bouton.color, Is.EqualTo(temps.couleurDuChoix));
            Assert.That(relance.Relances, Is.EqualTo(0), "la run repart sans geste");
            Assert.That(equipement.Equipement.Portes, Has.Count.GreaterThanOrEqualTo(2), "le héros finit la run avec moins de deux objets : la relance n'a rien à vider à côté de l'objet gardé");
            var garde = LePlusRare(equipement.Equipement.Portes);

            fin.Avancer(IMAGE_S, true, true);
            Assert.That(relance.Relances, Is.EqualTo(1), "un geste ne relance pas la run");
            Assert.That(fin.Ouvert, Is.False, "l'écran de fin reste ouvert sur la run relancée");
            Assert.That(fin.Toile.gameObject.activeSelf, Is.False);
            Assert.That(controle.CombatSuspendu, Is.False, "l'écran de fin garde le combat suspendu");
            Assert.That(run.Partie, Is.False, "la relance garde la run");
            Assert.That(run.NumeroDeLaSalle, Is.EqualTo(1));
            Assert.That(run.Cuivre, Is.EqualTo(0), "la relance ne vide pas la bourse");
            Assert.That(combo.Valeur, Is.EqualTo(0));
            SeulLeGardeEstPorte(garde, "après la relance de l'écran de fin");
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Attente), "la première salle n'attend pas");
            Assert.That(salle.Cercle.enabled, Is.True, "la première salle ne montre pas son cercle");
            Assert.That(porte.Ouverte || secondePorte.Ouverte, Is.False, "une porte reste ouverte");
            Assert.That(seuil.Pose, Is.False);
            Assert.That(controle.Tombe, Is.False);
            Assert.That(controle.PointsDeVie, Is.EqualTo(reglages.pointsDeVie));
            Assert.That(controle.transform.position, Is.EqualTo(relance.PlaceDeDepart), "le héros n'est pas relevé à sa place");
            Assert.That(boss.Vaincu || boss.Corps != null, Is.False, "le boss reste dans l'arène après la relance");
            Assert.That(horloge.ReglagesEnSections, Is.Null, "la relance ne revient pas au morceau des salles");
            Image(atteint + PAS);
            Assert.That(bourse.Ecrit, Is.EqualTo("0 cuivre"), "la bourse relancée n'est pas vide");
            Assert.That(mots.Mots, Is.Empty);

            fin.Avancer(IMAGE_S, true, true);
            Jouer(atteint + PAS, atteint + 20);
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Attente), "la run repart seule");
            Assert.That(relance.Relances, Is.EqualTo(1), "l'écran fermé relance encore");

            EntrerDansLeCercle(Math.Floor(atteint) + 1);
            Assert.That(run.Departs, Is.EqualTo(2));
            // Le morceau du boss a joué entre les deux runs : la graine compte ses échantillons avec ceux des salles.
            Assert.That(horloge.EchantillonsDeTousLesMorceaux, Is.GreaterThan(horloge.EchantillonsJoues), "aucun autre morceau n'a joué avant la nouvelle run : le cas ne prouve rien");
            Assert.That(run.Run.Graine, Is.EqualTo((ulong)horloge.EchantillonsDeTousLesMorceaux), "la nouvelle run ne part pas sur les échantillons joués à l'entrée, tous morceaux comptés");
            Assert.That(run.Run.Graine, Is.Not.EqualTo(premiere), "la nouvelle run reprend la graine de la première");
            Assert.That(salle.fichier.name, Is.EqualTo(run.Run.SallesTirees[0][0]), "la nouvelle run ne commence pas par sa première salle");
        }

        // Rouge d'abord : la durée écrite sur l'écran de fin est celle de l'horloge audio, au temps près, de l'entrée dans le
        // cercle à la chute du boss, sans le délai du départ du morceau du boss et avec une pause de quarante temps retirée ;
        // la mesure qui garderait la pause s'en écarte de quarante temps, et le test la voit fausse.
        [Test]
        public void LaDureeEcriteSurLEcranDeFinEstCelleDeLHorlogePauseRetiree()
        {
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            double instantDeLEntree = source.TempsDsp;
            bool pausee = false;
            JouerLaRunJusquALaFin(ou =>
            {
                if (pausee) return;
                pausee = true;
                controle.SuspendreLeCombat(true);
                Jouer(atteint + PAS, atteint + TEMPS_DE_PAUSE);
                controle.SuspendreLeCombat(false);
            });
            Assert.That(pausee, Is.True);
            Assert.That(fin.Ouvert, Is.True);
            Assert.That(boss.Vaincu, Is.True, "la run n'a pas fini au boss : le test ne prouve rien");

            double joue = source.TempsDsp - instantDeLEntree - temps.delaiDuDepart;
            double attendue = joue - TEMPS_DE_PAUSE * DureeDUnTemps;
            var lue = Regex.Match(fin.Duree.text, @"^Durée : (\d+) min (\d\d) s$");
            Assert.That(lue.Success, Is.True, "la durée n'est pas écrite « Durée : N min SS s » : " + fin.Duree.text);
            int ecrite = int.Parse(lue.Groups[1].Value) * 60 + int.Parse(lue.Groups[2].Value);
            Assert.That(ecrite, Is.EqualTo(fin.SecondesJouees));
            Assert.That(fin.SecondesJouees, Is.EqualTo((int)Math.Floor(run.Duree)), "l'écran ne dit pas la durée de la run, arrondie vers le bas");
            Assert.That(ecrite, Is.GreaterThanOrEqualTo(attendue - DureeDUnTemps - 1).And.LessThanOrEqualTo(attendue + DureeDUnTemps),
                "la durée écrite n'est pas celle de l'horloge, pause retirée : " + ecrite + " s pour " + attendue + " s");
            Assert.That(joue - ecrite, Is.GreaterThan((TEMPS_DE_PAUSE - 1) * DureeDUnTemps - 1), "la pause est comptée dans la durée écrite");
        }

        static ButtonControl Bouton(Keyboard clavier, Mouse souris, Gamepad manette, string moyen) =>
            moyen == "espace" ? clavier.spaceKey : moyen == "entree" ? clavier.enterKey : moyen == "sud" ? manette.buttonSouth : (ButtonControl)souris.leftButton;

        // Rouge d'abord : le bouton sud est aussi le dash, Espace aussi, et le clic est aussi l'attaque. La pression qui
        // repart ne fait aucun geste du héros, à son image comme aux suivantes tant que le bouton reste tenu ; le héros
        // relevé, la même pression fait son geste : le test sait voir un geste.
        [TestCase("sud", true, ActionDuHeros.Dash)]
        [TestCase("espace", true, ActionDuHeros.Dash)]
        [TestCase("clic", true, ActionDuHeros.Attaque)]
        [TestCase("entree", false, ActionDuHeros.Dash)]
        public void LaPressionQuiRepartNEstPasUnGesteDuHeros(string moyen, bool estAussiUnGeste, ActionDuHeros geste)
        {
            var clavier = InputSystem.AddDevice<Keyboard>();
            var souris = InputSystem.AddDevice<Mouse>();
            var manette = InputSystem.AddDevice<Gamepad>();
            var gestes = new List<GesteDuHeros>();
            controle.UnGesteEstJuge += gestes.Add;
            controle.Entrees.Activer();
            fin.Entrees.Activer();
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            FinirLaRunParLeCoeur();
            Assert.That(fin.Ouvert, Is.True, "l'écran de fin ne s'ouvre pas");
            ImageJouee(0);
            ImageJouee(reglages.delaiAvantLaRelance);
            Assert.That(fin.RelancePossible, Is.True, "le délai passé, le geste n'est pas lu");
            gestes.Clear();

            var bouton = Bouton(clavier, souris, manette, moyen);
            Press(bouton);
            ImageJouee();
            Assert.That(relance.Relances, Is.EqualTo(1), moyen + " ne relance pas la run");
            Assert.That(fin.Ouvert, Is.False);
            Assert.That(gestes, Is.Empty, moyen + " qui repart fait aussi " + (gestes.Count > 0 ? gestes[0].Action.ToString() : ""));
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre));
            for (int i = 0; i < 30; i++)
            {
                InputSystem.Update();
                ImageJouee();
            }
            Assert.That(gestes, Is.Empty, moyen + " tenu après la relance fait un geste");
            Assert.That(relance.Relances, Is.EqualTo(1), moyen + " tenu relance encore");
            Release(bouton);
            ImageJouee();
            Assert.That(gestes, Is.Empty, "relâcher fait un geste");

            if (!estAussiUnGeste) return;
            Press(bouton);
            ImageJouee();
            Assert.That(gestes.Select(g => g.Action), Is.EqualTo(new[] { geste }), moyen + " pressé héros relevé ne fait pas " + geste + " : le test ne prouve rien");
        }

        // L'écran de fin passe après le héros : la pression qui repart est lue par le héros d'abord.
        [Test]
        public void LEcranDeFinPasseApresLeHeros()
        {
            int Ordre(Type type) => type.GetCustomAttribute<DefaultExecutionOrder>()?.order ?? 0;
            Assert.That(Ordre(typeof(EcranDeFin)), Is.GreaterThan(Ordre(typeof(ControleDuHeros))), "l'écran de fin passe avant le héros");
            Assert.That(Ordre(typeof(EcranDuTemps)), Is.LessThan(Ordre(typeof(ControleDuHeros))));
        }

        // La pause ouverte par-dessus l'écran de fin lui prend la main : valider ne repart pas, la pression qui la referme
        // non plus, tant qu'elle reste tenue ; les actions du héros restent coupées quand la pause se referme.
        [Test]
        public void LaPauseOuverteParDessusNeRepartPasEtLeHerosResteSansGeste()
        {
            var manette = InputSystem.AddDevice<Gamepad>();
            var gestes = new List<GesteDuHeros>();
            controle.UnGesteEstJuge += gestes.Add;
            controle.Entrees.Activer();
            fin.Entrees.Activer();
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            FinirLaRunParLeCoeur();
            ImageJouee(0);
            ImageJouee(reglages.delaiAvantLaRelance);
            Assert.That(fin.RelancePossible, Is.True);

            // La pause s'ouvre : elle coupe les entrées du héros et garde le combat suspendu.
            controle.CouperLesEntrees(true);
            controle.SuspendreLeCombat(true);
            ImageJouee();
            Assert.That(fin.RelancePossible, Is.False, "l'écran de fin lit encore sous la pause");
            Press(manette.buttonSouth);
            ImageJouee();
            Assert.That(relance.Relances, Is.EqualTo(0), "valider sous la pause repart");

            // Elle se referme sur la même pression, tenue : rien ne repart, le héros ne fait aucun geste.
            controle.CouperLesEntrees(false);
            controle.SuspendreLeCombat(false);
            for (int i = 0; i < 30; i++)
            {
                InputSystem.Update();
                ImageJouee();
            }
            Assert.That(relance.Relances, Is.EqualTo(0), "le bouton tenu après la pause repart");
            Assert.That(gestes, Is.Empty, "le héros fait un geste sous l'écran de fin");
            Assert.That(controle.CombatSuspendu, Is.True, "la pause refermée rend le combat sous l'écran de fin");
            Release(manette.buttonSouth);
            ImageJouee();
            Assert.That(fin.RelancePossible, Is.True, "le bouton relâché, l'écran de fin ne lit plus");

            Press(manette.buttonSouth);
            ImageJouee();
            Assert.That(relance.Relances, Is.EqualTo(1), "une nouvelle pression ne repart pas");
            Assert.That(gestes, Is.Empty);
        }

        // ------------------------------- le bandeau et le panneau sous l'écran de fin

        // Le bandeau et le panneau des commandes, reliés à la run, se taisent quand la run est finie : l'écran de fin a la
        // parole ; relancée, le bandeau dit de nouveau la première salle et le panneau revient entier.
        [Test]
        public void LeBandeauLePanneauEtLesMotsSeTaisentSousLEcranDeFin()
        {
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

            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Nettoyer();
            bandeau.Actualiser();
            panneau.Actualiser();
            Assert.That(bandeau.Visible, Is.True, "le bandeau se tait avant la fin de la run : le test ne prouve rien");
            Assert.That(panneau.RappelVisible, Is.True, "le rappel se tait avant la fin de la run : le test ne prouve rien");
            Assert.That(mots.Mots, Is.Not.Empty, "aucun mot avant la fin de la run : le test ne prouve rien");

            FinirLaRunParLeCoeur();
            bandeau.Actualiser();
            panneau.Actualiser();
            Assert.That(fin.Ouvert, Is.True);
            Assert.That(bandeau.Visible, Is.False, "le bandeau parle sous l'écran de fin");
            Assert.That(bandeau.Toile.enabled, Is.False);
            Assert.That(panneau.Toile.enabled, Is.False, "le panneau des commandes reste allumé sous l'écran de fin");
            Assert.That(panneau.Visible || panneau.RappelVisible, Is.False);
            Assert.That(mots.Mots, Is.Empty, "un mot reste sous l'écran de fin");

            fin.Avancer(reglages.delaiAvantLaRelance, false, false);
            fin.Avancer(IMAGE_S, true, true);
            Assert.That(run.Partie, Is.False);
            bandeau.Actualiser();
            panneau.Actualiser();
            Assert.That(bandeau.Phrase, Is.EqualTo("Salle 1 sur 12"), "le bandeau ne revient pas après la relance");
            Assert.That(panneau.Visible, Is.True, "le panneau ne revient pas entier après la relance");
        }
    }
}
