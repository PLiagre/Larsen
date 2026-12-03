using System;
using System.Collections.Generic;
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
    // Les contraintes en scène, sur la scène d'essai de la run : chaque test pose son fichier du joueur dans un dossier
    // temporaire, jamais celui de la machine.
    //   - La victoire : à l'image où le boss engagé par la run tombe, l'état et le fichier comptent une victoire de plus,
    //     avant toute relance, et la relance la garde. Ni la mort (en salle, au boss), ni le boss battu par son cercle,
    //     sans run, n'en ajoutent.
    //   - Prendre et laisser : sans victoire, rien ne se prend et le fichier ne change pas ; avec une victoire, chaque
    //     changement s'enregistre tout de suite, dans l'ordre du fichier de run, et se relit par une run neuve. Pendant la
    //     run, rien ne change ; la run part avec les contraintes prises, ses poids sont ceux de leur nombre, et la mort les
    //     garde pour la suivante.
    //   - Le fichier du joueur : une contrainte que le fichier de run ne déclare plus est ignorée et dite au journal ; un
    //     fichier d'avant les victoires et les contraintes se lit tel quel, son répertoire et son objet gardé compris.
    public class ContraintesEnSceneTests : RunEnSceneEnEssai
    {
        const string HACHE = "hache-du-grand-ampli";
        const string PERLE = "perle-de-verre";
        const string COUPS_LOURDS = "coups-lourds";
        const string HALTE_SECHE = "halte-seche";
        const string DEBUT_DU_JOURNAL = "^SAUVEGARDE : ";

        // L'état écrit d'un joueur qui connaît le départ du butin, n'a rien gardé, compte `victoires` et a pris `prises`.
        string Etat(int victoires, params string[] prises) => new EtatDuJoueur(Butin, Butin.Depart, new Objet[0], victoires, prises).Ecrire();

        // L'état que le fichier à `chemin` contient, relu par le cœur avec le fichier de run du jeu.
        EtatDuJoueur Relire(string chemin)
        {
            Assert.That(File.Exists(chemin), Is.True, "le fichier du joueur n'existe pas : " + chemin);
            return EtatDuJoueur.Lire(File.ReadAllText(chemin), Butin, run.Plan);
        }

        static string[] Noms(IEnumerable<Contrainte> contraintes) => contraintes.Select(c => c.Nom).ToArray();

        Objet Nomme(string nom)
        {
            var objet = Butin.Trouver(nom);
            Assert.That(objet, Is.Not.Null, "le butin du jeu ne porte pas « " + nom + " »");
            return objet;
        }

        // Joue le combat du boss engagé, une image tous les quarts de temps du morceau du boss, chaque part vidée d'un coup à
        // l'image où sa phase entre. `aLaChute` se fait juste après le coup qui le fait tomber, avant toute autre image.
        void BattreLeBossEngage(Action aLaChute)
        {
            Assert.That(boss.Engage, Is.True, "le boss n'est pas engagé");
            int videes = 0;
            bool vue = false;
            for (int images = 0; !boss.Vaincu; images++)
            {
                Assert.That(images, Is.LessThan(TEMPS_MAX_PAR_SALLE / PAS), "le boss ne tombe pas");
                Image(atteint + PAS);
                var combat = boss.Combat;
                if (boss.Vaincu || combat == null || combat.Phase != videes || combat.Chancelle) continue;
                boss.Corps.Encaisser(reglages, COUP_QUI_VIDE, true);
                videes++;
                if (!boss.Vaincu) continue;
                vue = true;
                aLaChute();
            }
            Assert.That(vue, Is.True, "le boss est tombé sans le coup du test : la chute n'a pas été vue à son image");
            Assert.That(controle.Tombe, Is.False, "le héros est tombé pendant le combat du boss");
        }

        // ------------------------------- la victoire

        // Rouge d'abord : la run jouée jusqu'au boss, l'état et le fichier n'ont aucune victoire ; à l'image où le boss de la
        // run tombe, avant toute autre image et avant la relance, ils en ont une. La relance la garde, et le joueur peut
        // alors choisir ses contraintes.
        [Test]
        public void LaVictoireSEnregistreALImageOuLeBossDeLaRunTombe()
        {
            string chemin = UtiliserUnFichierDuJoueur(Etat(0));
            Assert.That(run.PeutChoisirDesContraintes, Is.False, "sans victoire, le joueur peut choisir des contraintes");
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            JouerJusquALaHalteDuBoss();
            Assert.That(Relire(chemin).Victoires, Is.EqualTo(0), "le fichier compte une victoire avant le boss");
            Franchir(0);
            Assert.That(run.AuBoss, Is.True, "la porte de la dernière halte ne mène pas au boss");

            BattreLeBossEngage(() =>
            {
                Assert.That(run.Finie, Is.True, "le boss de la run tombé ne finit pas la run");
                Assert.That(run.EtatDuJoueurLu.Victoires, Is.EqualTo(1), "l'état ne compte pas la victoire à l'image où le boss tombe");
                Assert.That(Relire(chemin).Victoires, Is.EqualTo(1), "le fichier ne compte pas la victoire à l'image où le boss tombe");
            });

            relance.Relancer();
            Assert.That(run.Partie, Is.False, "la relance n'a pas clos la run");
            Assert.That(run.EtatDuJoueurLu.Victoires, Is.EqualTo(1), "la relance perd la victoire");
            Assert.That(Relire(chemin).Victoires, Is.EqualTo(1), "le fichier perd la victoire à la relance");
            Assert.That(run.PeutChoisirDesContraintes, Is.True, "après la victoire, le joueur ne peut pas choisir ses contraintes");
        }

        // Le boss affronté par son cercle, sans run, puis battu : aucune victoire, ni dans l'état ni dans le fichier.
        [Test]
        public void LeBossBattuParSonCercleNAjouteAucuneVictoire()
        {
            string chemin = UtiliserUnFichierDuJoueur(Etat(0));
            string avant = File.ReadAllText(chemin);
            controle.Placer(boss.cercle.position + Vector3.up);
            Physics.SyncTransforms();
            Image(atteint + PAS);
            Assert.That(boss.Engage, Is.True, "le héros dans le cercle du boss ne l'engage pas");
            Assert.That(run.Partie, Is.False, "une run est partie par le cercle du boss");

            BattreLeBossEngage(() => { });
            Image(atteint + PAS);
            Assert.That(run.EtatDuJoueurLu.Victoires, Is.EqualTo(0), "le boss battu par son cercle compte une victoire");
            Assert.That(File.ReadAllText(chemin), Is.EqualTo(avant), "le boss battu par son cercle change le fichier du joueur");
            relance.Relancer();
            Assert.That(run.EtatDuJoueurLu.Victoires, Is.EqualTo(0), "la relance après le boss du cercle compte une victoire");
            Assert.That(run.PeutChoisirDesContraintes, Is.False);
        }

        // Le héros tombe face au boss de la run : la fin notée et la relance n'ajoutent aucune victoire.
        [Test]
        public void LaMortAuBossNAjouteAucuneVictoire()
        {
            string chemin = UtiliserUnFichierDuJoueur(Etat(0));
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            JouerJusquALaHalteDuBoss();
            Franchir(0);
            Assert.That(run.AuBoss, Is.True, "la porte de la dernière halte ne mène pas au boss");
            controle.Recevoir(controle.PointsDeVie);
            Assert.That(controle.Tombe, Is.True);
            Image(atteint + PAS);
            Assert.That(run.FinNotee, Is.True, "la fin n'est pas notée après la chute au boss");
            Assert.That(Relire(chemin).Victoires, Is.EqualTo(0), "la mort au boss compte une victoire dans le fichier");
            relance.Relancer();
            Assert.That(run.EtatDuJoueurLu.Victoires, Is.EqualTo(0), "la relance après la mort au boss compte une victoire");
            Assert.That(Relire(chemin).Victoires, Is.EqualTo(0));
        }

        // ------------------------------- prendre et laisser

        // Rouge d'abord : sans victoire, prendre ne fait rien et le fichier ne change pas d'un octet.
        [Test]
        public void SansVictoireRienNeSePrend()
        {
            string chemin = UtiliserUnFichierDuJoueur(Etat(0));
            string avant = File.ReadAllText(chemin);
            Assert.That(run.Plan.Contraintes, Is.Not.Empty, "le fichier de run du jeu ne déclare aucune contrainte : le test ne prouve rien");
            Assert.That(run.PeutChoisirDesContraintes, Is.False, "sans victoire, le joueur peut choisir des contraintes");
            Assert.That(run.Basculer(COUPS_LOURDS), Is.False, "une contrainte se prend sans victoire");
            Assert.That(run.Contraintes, Is.Empty);
            Assert.That(File.ReadAllText(chemin), Is.EqualTo(avant), "le fichier change sans victoire");
        }

        // Rouge d'abord : avec une victoire, chaque contrainte prise ou laissée s'enregistre tout de suite, dans l'ordre du
        // fichier de run quel que soit l'ordre où on les prend, et une run neuve sur le même fichier la relit. Un nom que le
        // fichier de run ne déclare pas ne change rien.
        [Test]
        public void PrendreEtLaisserSEnregistrentEtSeRelisent()
        {
            string chemin = UtiliserUnFichierDuJoueur(Etat(1));
            Assert.That(run.PeutChoisirDesContraintes, Is.True, "avec une victoire, le joueur ne peut pas choisir de contrainte");
            Assert.That(run.Contraintes, Is.Empty);

            Assert.That(run.Basculer(HALTE_SECHE), Is.True, "la halte sèche ne se prend pas");
            Assert.That(Noms(run.Contraintes), Is.EqualTo(new[] { HALTE_SECHE }));
            Assert.That(Relire(chemin).Contraintes, Is.EqualTo(new[] { HALTE_SECHE }), "la contrainte prise ne s'enregistre pas tout de suite");

            Assert.That(run.Basculer(COUPS_LOURDS), Is.True, "les coups lourds ne se prennent pas");
            Assert.That(Noms(run.Contraintes), Is.EqualTo(new[] { COUPS_LOURDS, HALTE_SECHE }), "les contraintes ne sont pas dans l'ordre du fichier de run");
            Assert.That(Relire(chemin).Contraintes, Is.EqualTo(new[] { COUPS_LOURDS, HALTE_SECHE }), "le fichier ne garde pas les contraintes dans l'ordre du fichier de run");
            Assert.That(run.EstPrise(COUPS_LOURDS), Is.True);
            Assert.That(run.EstPrise("ennemis-endurcis"), Is.False);
            Assert.That(Relire(chemin).Victoires, Is.EqualTo(1), "prendre une contrainte perd la victoire");

            string avant = File.ReadAllText(chemin);
            Assert.That(run.Basculer("contrainte-inconnue"), Is.False, "un nom que le fichier de run ne déclare pas se prend");
            Assert.That(File.ReadAllText(chemin), Is.EqualTo(avant), "un nom inconnu change le fichier");

            var neuve = RunNeuveSur(chemin);
            Assert.That(Noms(neuve.Contraintes), Is.EqualTo(new[] { COUPS_LOURDS, HALTE_SECHE }), "une run neuve ne relit pas les contraintes prises");

            Assert.That(run.Basculer(HALTE_SECHE), Is.True, "la halte sèche ne se laisse pas");
            Assert.That(Noms(run.Contraintes), Is.EqualTo(new[] { COUPS_LOURDS }));
            Assert.That(Relire(chemin).Contraintes, Is.EqualTo(new[] { COUPS_LOURDS }), "la contrainte laissée ne s'enregistre pas tout de suite");
            Assert.That(Noms(RunNeuveSur(chemin).Contraintes), Is.EqualTo(new[] { COUPS_LOURDS }), "une run neuve ne relit pas la contrainte laissée");
        }

        // La run part avec les contraintes prises : elle les garde, ses poids sont ceux de leur nombre, et rien ne se prend ni
        // ne se laisse pendant qu'elle se joue. Le héros tombé, la relance les garde pour la suivante, avec la victoire, et
        // le joueur peut de nouveau choisir.
        [Test]
        public void LaRunPartAvecLesContraintesPrisesEtLaMortLesGarde()
        {
            string chemin = UtiliserUnFichierDuJoueur(Etat(1, COUPS_LOURDS, HALTE_SECHE));
            Assert.That(Noms(run.Contraintes), Is.EqualTo(new[] { COUPS_LOURDS, HALTE_SECHE }));
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);

            Assert.That(Noms(run.Run.Contraintes), Is.EqualTo(new[] { COUPS_LOURDS, HALTE_SECHE }), "la run du cœur ne part pas avec les contraintes prises");
            Assert.That(Noms(run.Contraintes), Is.EqualTo(new[] { COUPS_LOURDS, HALTE_SECHE }), "les contraintes de la run en cours ne sont pas celles prises");
            var deux = run.Plan.PoidsDuButin(2, Butin);
            foreach (Rarete rarete in Enum.GetValues(typeof(Rarete)))
                Assert.That(run.Run.Poids(rarete), Is.EqualTo(deux[(int)rarete]), "le poids " + Butin.Nom(rarete) + " de la run n'est pas celui de deux contraintes");
            Assert.That(run.Run.Poids(Rarete.Commun), Is.LessThan(Butin.Poids(Rarete.Commun)), "deux contraintes ne font pas baisser le commun : le test ne prouve rien");

            string avant = File.ReadAllText(chemin);
            Assert.That(run.PeutChoisirDesContraintes, Is.False, "le joueur peut choisir pendant la run");
            Assert.That(run.Basculer(COUPS_LOURDS), Is.False, "une contrainte se laisse pendant la run");
            Assert.That(run.Basculer("ennemis-endurcis"), Is.False, "une contrainte se prend pendant la run");
            Assert.That(File.ReadAllText(chemin), Is.EqualTo(avant), "le fichier change pendant la run");

            controle.Recevoir(controle.PointsDeVie);
            Assert.That(controle.Tombe, Is.True);
            Image(atteint + PAS);
            Assert.That(run.FinNotee, Is.True, "la fin n'est pas notée après la chute");
            Assert.That(Relire(chemin).Contraintes, Is.EqualTo(new[] { COUPS_LOURDS, HALTE_SECHE }), "la fin notée perd les contraintes");
            Assert.That(Relire(chemin).Victoires, Is.EqualTo(1), "la fin notée perd la victoire, ou la mort en ajoute une");

            relance.Relancer();
            Assert.That(run.Partie, Is.False);
            var relu = Relire(chemin);
            Assert.That(relu.Contraintes, Is.EqualTo(new[] { COUPS_LOURDS, HALTE_SECHE }), "la relance perd les contraintes");
            Assert.That(relu.Victoires, Is.EqualTo(1), "la mort en salle change les victoires");
            Assert.That(Noms(run.Contraintes), Is.EqualTo(new[] { COUPS_LOURDS, HALTE_SECHE }));
            Assert.That(run.PeutChoisirDesContraintes, Is.True, "après la relance, le joueur ne peut plus choisir");
        }

        // L'entrée d'une halte enregistre les rencontres sans perdre ni la victoire ni les contraintes.
        [Test]
        public void LEntreeDUneHalteGardeVictoiresEtContraintes()
        {
            string chemin = UtiliserUnFichierDuJoueur(Etat(3, COUPS_LOURDS));
            AllerJusquALaPorteDeLaHalte();
            EntrerDansLaHalte();
            Assert.That(run.Run.Rencontres, Is.Not.Empty, "l'étal ne fait rien rencontrer : le fichier ne s'écrit pas, le test ne prouve rien");
            var relu = Relire(chemin);
            Assert.That(relu.Repertoire.Count, Is.GreaterThan(Butin.Depart.Count), "le fichier de la halte n'a pas les rencontres : il n'a pas été écrit");
            Assert.That(relu.Victoires, Is.EqualTo(3), "l'entrée de la halte perd les victoires");
            Assert.That(relu.Contraintes, Is.EqualTo(new[] { COUPS_LOURDS }), "l'entrée de la halte perd les contraintes");
        }

        // Une run et un équipement neufs, reliés comme ceux de l'essai, qui lisent le fichier du joueur à `chemin`.
        ControleDeLaRun RunNeuveSur(string chemin)
        {
            var equipementNeuf = Poser(new GameObject("Équipement d'une run neuve")).AddComponent<EquipementDuHeros>();
            equipementNeuf.fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            Assert.That(equipementNeuf.Preparer(), Is.True, "le fichier d'objets du jeu est refusé : " + equipementNeuf.Refus);
            var neuve = Poser(new GameObject("Run neuve")).AddComponent<ControleDeLaRun>();
            neuve.fichier = run.fichier;
            neuve.salles = run.salles;
            neuve.salle = salle;
            neuve.heros = controle;
            neuve.horloge = horloge;
            neuve.equipement = equipementNeuf;
            neuve.seuil = seuil;
            neuve.reglages = reglagesDeLaRun;
            neuve.boss = boss;
            neuve.UtiliserLeFichierDuJoueur(chemin);
            Assert.That(neuve.Preparer(), Is.True, "la run neuve ne se prépare pas : " + neuve.Refus);
            Assert.That(neuve.FichierDuJoueurLu, Is.True, "la run neuve ne lit pas le fichier du joueur");
            return neuve;
        }

        // ------------------------------- le fichier du joueur

        // Une contrainte que le fichier de run ne déclare plus est ignorée, et le journal la nomme ; le reste du fichier est
        // lu : les victoires, l'autre contrainte, le répertoire et l'objet gardé.
        [Test]
        public void UneContrainteDisparueEstIgnoreeEtDite()
        {
            LogAssert.Expect(LogType.Warning, new Regex(DEBUT_DU_JOURNAL + ".*tempete-de-feu"));
            UtiliserUnFichierDuJoueur("connu " + HACHE + "\ngarde " + PERLE + "\nvictoires 2\ncontrainte tempete-de-feu\ncontrainte " + COUPS_LOURDS + "\n");
            var perle = Nomme(PERLE);
            Assert.That(run.FichierDuJoueurLu, Is.True, "le fichier n'est pas lu");
            Assert.That(run.EtatDuJoueur.Victoires, Is.EqualTo(2), "les victoires ne sont pas lues");
            Assert.That(run.EtatDuJoueur.Contraintes, Is.EqualTo(new[] { COUPS_LOURDS }), "la contrainte disparue n'est pas ignorée, ou l'autre est perdue");
            Assert.That(Noms(run.Contraintes), Is.EqualTo(new[] { COUPS_LOURDS }));
            Assert.That(run.EtatDuJoueur.Repertoire, Is.EqualTo(new[] { Nomme(HACHE), perle }), "le répertoire n'est pas la hache et la perle");
            Assert.That(run.EtatDuJoueur.Gardes, Is.EqualTo(new[] { perle }), "la perle n'est pas gardée");
            Assert.That(equipement.Equipement.Portes, Is.EqualTo(new[] { perle }), "la perle gardée n'est pas portée");
        }

        // Un fichier d'avant les victoires et les contraintes se lit tel quel : son répertoire et son objet gardé restent,
        // aucune victoire, aucune contrainte, et rien ne se prend.
        [Test]
        public void UnFichierDAvantSeLitTelQuel()
        {
            UtiliserUnFichierDuJoueur("connu " + HACHE + "\ngarde " + PERLE + "\n");
            var perle = Nomme(PERLE);
            Assert.That(run.FichierDuJoueurLu, Is.True, "le fichier d'avant n'est pas lu");
            Assert.That(run.EtatDuJoueur.Repertoire, Is.EqualTo(new[] { Nomme(HACHE), perle }), "le répertoire d'avant est perdu");
            Assert.That(run.EtatDuJoueur.Gardes, Is.EqualTo(new[] { perle }), "l'objet gardé d'avant est perdu");
            Assert.That(equipement.Equipement.Portes, Is.EqualTo(new[] { perle }), "l'objet gardé d'avant n'est pas porté");
            Assert.That(run.EtatDuJoueur.Victoires, Is.EqualTo(0));
            Assert.That(run.Contraintes, Is.Empty);
            Assert.That(run.PeutChoisirDesContraintes, Is.False, "un fichier d'avant permet de choisir des contraintes");
        }
    }
}
