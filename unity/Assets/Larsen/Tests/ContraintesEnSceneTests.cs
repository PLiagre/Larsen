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
    //   - Les quatre chiffres, sur les données du jeu, chaque mesure avec puis sans sa contrainte : les ennemis de la
    //     première série (contact 90 puis 60, tireur 45 puis 30, lourd 180 puis 120) ; le boss engagé par la run (375 puis
    //     250 en première phase), sa barre pleine puis à moitié vide à mi-vie, et 250 par son cercle même la contrainte
    //     prise ; un coup de contact (2 puis 1) et de lourd (3 puis 2), rien pour un coup qui ne coûte rien, 1 hors d'une
    //     run ; un héros à 1 point qui entre à la halte (3 puis 5) ; la deuxième vague de `serie-3-salle-4` (6 temps après
    //     la première, puis 12).
    //   - Les pierres devant le cercle, par la manette simulée : sans victoire, aucune, et le bouton ne fait rien ; avec une
    //     victoire, une par contrainte, dans l'ordre du fichier, hors de portée de la place de départ ; le bouton prend
    //     puis laisse la contrainte de la pierre à portée, l'allume puis l'éteint, sonne une note chaque fois et
    //     l'enregistre, sans nourrir ni le combo ni l'ultime ; elles se retirent à l'image du départ et reviennent à la
    //     relance, allumées comme avant.
    //   - La carte devant une pierre : après une victoire, devant chacune des quatre, elle dit ses quatre lignes (le nom, l'effet
    //     chiffré, « butin : 0 sur 3 », « B | F : prendre ») ; le bouton les refait tout de suite (« butin : 1 sur 3 », « B | F :
    //     laisser »), et le compte s'arrête à trois. Hors de portée, sans victoire ou les entrées coupées, elle se cache.
    //   - La pause dit les contraintes sur une seule rangée sous les emplacements : absente sans contrainte (son objet éteint,
    //     le panneau de la même hauteur), « Contraintes : coups lourds, halte seche » avec celles prises avant le cercle, puis
    //     les mêmes quand la run est partie ; avec les quatre, elle tient sur une rangée aux quatre tailles d'écran, et un
    //     texte trop long est vu.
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

        Gamepad manette;
        PierresDesContraintes pierres;
        CarteDuButin carte;

        // La scène d'essai de la run, plus la manette simulée, et les pierres des contraintes reliées comme
        // celles de l'arène.
        public override void Setup()
        {
            base.Setup();
            manette = InputSystem.AddDevice<Gamepad>();
            // Hors du jeu lancé, le héros n'active pas ses entrées de lui-même.
            controle.Entrees.Activer();
            pierres = Poser(new GameObject("Pierres d'essai")).AddComponent<PierresDesContraintes>();
            pierres.reglages = reglagesDeLaRun;
            pierres.run = run;
            pierres.heros = controle;
            pierres.seuil = seuil;
            pierres.salle = salle;
            pierres.boss = boss;
            pierres.horloge = horloge;
            pierres.matiere = salle.matiereDuCercle;
            pierres.Brancher();
            carte = Poser(new GameObject("Carte d'essai")).AddComponent<CarteDuButin>();
            carte.seuil = seuil;
            carte.reglages = reglagesDuButin;
            carte.marchand = marchand;
            carte.pierres = pierres;
            carte.NomDeLaTouche = touche => touche.ToUpperInvariant();
        }

        public override void TearDown()
        {
            controle.Entrees.Dispose();
            base.TearDown();
        }

        // Une image jouée par le héros, puis par les pierres, dans l'ordre du jeu.
        void ImageDesPierres()
        {
            controle.JouerUneImage(IMAGE_S);
            pierres.Actualiser();
        }

        // Le bouton d'équipement de la manette pressé une image, puis relâché.
        void PresserEquiper()
        {
            Press(manette.buttonEast);
            ImageDesPierres();
            Release(manette.buttonEast);
            ImageDesPierres();
        }

        // Le héros posé sur la pierre de la contrainte `nom`.
        void AllerALaPierre(string nom)
        {
            controle.Placer(pierres.PositionDe(nom) + Vector3.up);
            Physics.SyncTransforms();
            Assert.That(pierres.NomAPortee(), Is.EqualTo(nom), "le héros sur la pierre « " + nom + " » ne l'a pas à portée");
        }

        // Les pierres se voient chacune, allumées quand leur contrainte est prise, éteintes sinon.
        void LesPierresSontAllumeesSelon(string ou, params string[] prises)
        {
            Assert.That(pierres.Dressees, Is.True, ou + " : les pierres ne sont pas dressées");
            foreach (var nom in pierres.Noms)
            {
                Assert.That(pierres.FormeVisible(nom), Is.True, ou + " : la pierre « " + nom + " » ne se voit pas");
                var attendue = prises.Contains(nom) ? reglagesDeLaRun.couleurDUnePierreAllumee : reglagesDeLaRun.couleurDUnePierreEteinte;
                // La couleur relue sur le rendu passe par des flottants : elle se compare au millième.
                var lue = (Vector4)pierres.CouleurDe(nom);
                Assert.That(Vector4.Distance(lue, attendue), Is.LessThan(1e-3f), ou + " : la pierre « " + nom + " » devrait être " + (prises.Contains(nom) ? "allumée" : "éteinte") + ", elle est " + lue);
            }
        }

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
            neuve.lieux = run.lieux;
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

        // ------------------------------- les quatre chiffres, avec puis sans leur contrainte

        // Rouge d'abord : la première série jouée, chaque ennemi entre avec la vie de son type, endurcie quand la run a pris
        // « ennemis endurcis » : un contact a 90 points puis 60 sans elle, un tireur 45 puis 30, un lourd 180 puis 120. La
        // série 1 présente les trois types : un type jamais vu est un échantillon vide, qui échoue.
        [TestCase(true, 90, 45, 180, TestName = "LesEnnemisDeLaRunEntrentEndurcis")]
        [TestCase(false, 60, 30, 120, TestName = "LesEnnemisDeLaRunEntrentSansContrainteALaVieDuReglage")]
        public void LesEnnemisDUneSalleDeLaRunOntLaVieDeLaContrainte(bool avec, int contact, int tireur, int lourd)
        {
            UtiliserUnFichierDuJoueur(avec ? Etat(1, "ennemis-endurcis") : Etat(1));
            var attendues = new Dictionary<string, int> { ["contact"] = contact, ["tireur"] = tireur, ["lourd"] = lourd };
            var vues = new Dictionary<string, List<float>>();
            var suivis = new HashSet<ControleDeLEnnemi>();
            salle.UneVagueEstPartie += _ =>
            {
                foreach (var ennemi in salle.Ennemis)
                {
                    if (!suivis.Add(ennemi)) continue;
                    string type = ennemi.reglages.type;
                    if (!vues.ContainsKey(type)) vues[type] = new List<float>();
                    vues[type].Add(ennemi.Automate.PointsDeVie);
                    Assert.That(ennemi.Automate.VieDeDepart, Is.EqualTo(ennemi.Automate.PointsDeVie), type + " : sa vie de départ, celle de son retour, n'est pas celle de son entrée");
                }
            };
            AllerJusquALaPorteDeLaHalte();
            foreach (var paire in attendues)
            {
                Assert.That(vues.ContainsKey(paire.Key), Is.True, "aucun " + paire.Key + " n'est entré dans la première série : l'échantillon est vide");
                Assert.That(vues[paire.Key], Has.All.EqualTo((float)paire.Value), "un " + paire.Key + " n'entre pas avec " + paire.Value + " points");
            }
        }

        // Rouge d'abord : le boss engagé par la porte de la run a 375 points en première phase sous « ennemis endurcis », 250
        // sans elle. Sa barre part pleine à l'entrée de la phase, et se vide de moitié quand il perd la moitié de cette vie :
        // elle se mesure à la vie endurcie, pas à celle du plan.
        [TestCase(true, 375, TestName = "LeBossDeLaRunEstEndurciEtSaBarreSuitSaVie")]
        [TestCase(false, 250, TestName = "LeBossDeLaRunSansContrainteALaVieDuPlan")]
        public void LeBossDeLaRunALaVieDeLaContrainteEtSaBarreLaSuit(bool avec, int vie)
        {
            UtiliserUnFichierDuJoueur(avec ? Etat(1, "ennemis-endurcis") : Etat(1));
            Assert.That(boss.Plan.Phases[0].Vie, Is.EqualTo(250), "la première phase du boss du jeu n'a pas 250 points : le test lit autre chose");
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            JouerJusquALaHalteDuBoss();
            Franchir(0);
            Assert.That(run.AuBoss, Is.True, "la porte de la dernière halte ne mène pas au boss");
            Assert.That(boss.Combat.VieDeLaPhase(0), Is.EqualTo(vie), "la première phase du boss de la run n'a pas " + vie + " points");
            Assert.That(boss.Combat.VieDeLaPart, Is.EqualTo(vie), "la part du boss de la run ne part pas de " + vie + " points");

            var barre = Poser(new GameObject("Barre du boss d'essai")).AddComponent<BarreDuBoss>();
            barre.boss = boss;
            for (int images = 0; boss.Combat.Phase != 0 || boss.Combat.Chancelle; images++)
            {
                Assert.That(images, Is.LessThan(TEMPS_MAX_PAR_SALLE / PAS), "la première phase du boss ne s'entend pas");
                Image(atteint + PAS);
            }
            barre.Actualiser();
            Assert.That(barre.Allumee(0), Is.True, "la part de la première phase n'est pas allumée");
            Assert.That(barre.Remplissage(0), Is.EqualTo(1f).Within(1e-4), "la part de la première phase ne part pas pleine");

            int moitie = vie / 2;
            boss.Corps.Encaisser(reglages, moitie, true);
            Assert.That(boss.Combat.VieDeLaPart, Is.EqualTo(vie - moitie), "le coup du test ne mord pas sur la part : la barre ne prouve rien");
            barre.Actualiser();
            Assert.That(barre.Remplissage(0), Is.EqualTo((vie - moitie) / (float)vie).Within(1e-4), "la barre ne se vide pas de moitié à mi-vie de la phase");
        }

        // Le boss affronté par son cercle, sans run, garde la vie du plan, même quand l'état porte « ennemis endurcis ».
        [Test]
        public void LeBossDuCercleGardeLaVieDuPlanMemeAvecLaContraintePrise()
        {
            UtiliserUnFichierDuJoueur(Etat(1, "ennemis-endurcis"));
            Assert.That(run.EstPrise("ennemis-endurcis"), Is.True);
            controle.Placer(boss.cercle.position + Vector3.up);
            Physics.SyncTransforms();
            Image(atteint + PAS);
            Assert.That(boss.Engage, Is.True, "le héros dans le cercle du boss ne l'engage pas");
            Assert.That(run.Partie, Is.False);
            Assert.That(boss.Combat.VieDeLaPhase(0), Is.EqualTo(250), "le boss du cercle prend la contrainte de la run");
            Assert.That(boss.Combat.VieDeLaPart, Is.EqualTo(250));
        }

        // Rouge d'abord : sous « coups lourds », un coup de contact retire 2 points au héros au lieu de 1, un coup de lourd 3
        // au lieu de 2, et un coup qui ne coûte rien (paré, renvoyé, traversé) ne coûte toujours rien. Sans elle, 1 et 2.
        // Après la relance, hors d'une run, le contact retire de nouveau 1 point.
        [TestCase(true, 2, 3, TestName = "UnCoupRecuCouteUnPointDePlusSousCoupsLourds")]
        [TestCase(false, 1, 2, TestName = "UnCoupRecuCouteSesPointsSansContrainte")]
        public void UnCoupRecuCouteLesPointsDeLaContrainte(bool avec, int parLeContact, int parLeLourd)
        {
            var catalogue = TroisEnnemisTests.CatalogueLivre();
            int contact = catalogue.Trouver("contact").degatsDuCoup;
            int lourd = catalogue.Trouver("lourd").degatsDuCoup;
            Assert.That(contact, Is.EqualTo(1), "le coup de contact du jeu ne retire pas 1 point : le test lit autre chose");
            Assert.That(lourd, Is.EqualTo(2), "le coup de lourd du jeu ne retire pas 2 points : le test lit autre chose");
            UtiliserUnFichierDuJoueur(avec ? Etat(1, COUPS_LOURDS) : Etat(1));
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);

            int vie = controle.PointsDeVie;
            Assert.That(vie, Is.EqualTo(reglages.pointsDeVie).And.EqualTo(5), "le héros n'a pas ses 5 points au départ de la run");
            controle.Recevoir(contact, "contact");
            Assert.That(controle.PointsDeVie, Is.EqualTo(vie - parLeContact), "un coup de contact ne retire pas " + parLeContact + " points");
            controle.Recevoir(0, "contact");
            Assert.That(controle.PointsDeVie, Is.EqualTo(vie - parLeContact), "un coup qui ne coûte rien retire des points");
            controle.Recevoir(lourd, "lourd");
            Assert.That(controle.PointsDeVie, Is.EqualTo(Math.Max(0, vie - parLeContact - parLeLourd)), "un coup de lourd ne retire pas " + parLeLourd + " points");

            Image(atteint + PAS);
            relance.Relancer();
            Assert.That(run.Partie, Is.False, "la relance n'a pas clos la run");
            Assert.That(controle.PointsDeVie, Is.EqualTo(5));
            controle.Recevoir(contact, "contact");
            Assert.That(controle.PointsDeVie, Is.EqualTo(4), "hors d'une run, un coup de contact coûte encore le point de la contrainte");
        }

        // Rouge d'abord : sous « halte sèche », un héros à 1 point qui entre à la halte en a 3 ; sans elle, ses 5.
        [TestCase(true, 3, TestName = "LaHalteSecheNeRendQueDeuxPoints")]
        [TestCase(false, 5, TestName = "LaHalteSansContrainteRendLaViePleine")]
        public void LaHalteRendLesPointsDeLaContrainte(bool avec, int apres)
        {
            UtiliserUnFichierDuJoueur(avec ? Etat(1, HALTE_SECHE) : Etat(1));
            AllerJusquALaPorteDeLaHalte();
            controle.Recevoir(controle.PointsDeVie - 1);
            Assert.That(controle.PointsDeVie, Is.EqualTo(1), "le héros n'est pas à 1 point avant la halte");
            EntrerDansLaHalte();
            Assert.That(controle.PointsDeVie, Is.EqualTo(apres), "le héros à 1 point n'a pas " + apres + " points à l'entrée de la halte");
        }

        // Rouge d'abord : sous « vagues pressées », la deuxième vague de `serie-3-salle-4` part par ses temps 6 temps après
        // la première ; sans elle, 12. La salle de la run joue ce fichier à la place de sa première salle tirée, avec les
        // chiffres que la run lui a donnés ; aucun ennemi n'est abattu, pour que la vague parte par ses temps.
        [TestCase(true, 6, TestName = "LaDeuxiemeVagueEstPresseeSousVaguesPressees")]
        [TestCase(false, 12, TestName = "LaDeuxiemeVagueGardeSonDelaiSansContrainte")]
        public void LaDeuxiemeVagueEstDueAuDelaiDeLaContrainte(bool avec, int ecart)
        {
            UtiliserUnFichierDuJoueur(avec ? Etat(1, "vagues-pressees") : Etat(1));
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            var fichier = run.salles.First(f => f.name == "serie-3-salle-4");
            Assert.That(salle.Charger(fichier), Is.True, "serie-3-salle-4 est refusée : " + salle.Refus);
            var departs = new List<DepartDeVague>();
            salle.UneVagueEstPartie += depart => departs.Add(depart);
            salle.Lancer();
            for (int images = 0; departs.Count < 2; images++)
            {
                Assert.That(images, Is.LessThan(TEMPS_MAX_PAR_SALLE / PAS), "la deuxième vague de serie-3-salle-4 ne part pas");
                Image(atteint + PAS);
            }
            Assert.That(departs[1].Cause, Is.EqualTo(CauseDuDepart.Temps), "la deuxième vague n'est pas partie par ses temps : le relevé ne prouve rien");
            Assert.That(departs[1].Temps - departs[0].Temps, Is.EqualTo(ecart), "la deuxième vague de serie-3-salle-4 ne part pas " + ecart + " temps après la première");
        }

        // ------------------------------- les pierres devant le cercle

        // Rouge d'abord : sans victoire, aucune pierre ne se dresse, et le bouton d'équipement pressé là où se tiendrait une
        // pierre ne prend rien, ne sonne rien et ne change pas le fichier.
        [Test]
        public void SansVictoireAucunePierreEtLeBoutonNeFaitRien()
        {
            string chemin = UtiliserUnFichierDuJoueur(Etat(0));
            string avant = File.ReadAllText(chemin);
            ImageDesPierres();
            Assert.That(pierres.Dressees, Is.False, "les pierres se dressent sans victoire");
            Assert.That(pierres.Noms, Is.Empty);
            Assert.That(pierres.GetComponentsInChildren<MeshRenderer>(false), Is.Empty, "une pierre se voit sans victoire");

            var depart = run.PlaceDeDepart;
            var places = PierresDesContraintes.Places(reglagesDeLaRun, depart, MarchandDeLaHalte.MilieuDesPortes(salle, depart), MarchandDeLaHalte.SolDe(salle), run.Plan.Contraintes.Count);
            Assert.That(places, Has.Count.EqualTo(4), "le fichier de run du jeu ne déclare pas quatre contraintes : le test ne prouve rien");
            controle.Placer(places[1] + Vector3.up);
            Physics.SyncTransforms();
            PresserEquiper();
            Assert.That(pierres.Basculements, Is.EqualTo(0), "le bouton prend une contrainte sans victoire");
            Assert.That(pierres.NotesJouees, Is.EqualTo(0), "une note sonne sans victoire");
            Assert.That(run.Contraintes, Is.Empty);
            Assert.That(File.ReadAllText(chemin), Is.EqualTo(avant), "le bouton change le fichier sans victoire");
        }

        // Rouge d'abord : avec une victoire, une pierre se dresse par contrainte du fichier de run, dans son ordre, chacune à
        // sa place, toutes éteintes ; le héros à sa place de départ n'en a aucune à portée.
        [Test]
        public void AvecUneVictoireUnePierreParContrainteDansLOrdreDuFichier()
        {
            UtiliserUnFichierDuJoueur(Etat(1));
            ImageDesPierres();
            Assert.That(pierres.Noms, Is.EqualTo(Noms(run.Plan.Contraintes)), "les pierres ne sont pas une par contrainte, dans l'ordre du fichier");
            Assert.That(pierres.Noms, Has.Count.EqualTo(4));
            LesPierresSontAllumeesSelon("avant le cercle");
            var depart = run.PlaceDeDepart;
            var places = PierresDesContraintes.Places(reglagesDeLaRun, depart, MarchandDeLaHalte.MilieuDesPortes(salle, depart), MarchandDeLaHalte.SolDe(salle), 4);
            for (int i = 0; i < 4; i++)
                Assert.That(Vector3.Distance(pierres.PositionDe(pierres.Noms[i]), places[i]), Is.LessThan(1e-4f), "la pierre " + i + " n'est pas à sa place");
            Assert.That(pierres.NomAPortee(), Is.Null, "le héros à sa place de départ a déjà une pierre à portée");
        }

        // Rouge d'abord : devant la deuxième pierre, le bouton d'équipement prend « coups lourds » : la pierre s'allume, la note
        // de la prise sonne, le fichier l'enregistre. Pressé encore, il la laisse : la pierre s'éteint, la note de l'abandon
        // sonne, le fichier ne la porte plus. Ni le combo ni l'ultime ne bougent ; hors de portée, rien.
        [Test]
        public void LeBoutonPrendPuisLaisseUneContrainteSurSaPierre()
        {
            string chemin = UtiliserUnFichierDuJoueur(Etat(1));
            ImageDesPierres();
            Assert.That(pierres.Noms[1], Is.EqualTo(COUPS_LOURDS), "la deuxième pierre n'est pas celle des coups lourds");

            AllerALaPierre(COUPS_LOURDS);
            PresserEquiper();
            Assert.That(pierres.Basculements, Is.EqualTo(1), "le bouton ne prend pas la contrainte de la pierre");
            Assert.That(run.EstPrise(COUPS_LOURDS), Is.True);
            Assert.That(Relire(chemin).Contraintes, Is.EqualTo(new[] { COUPS_LOURDS }), "la contrainte prise ne s'enregistre pas tout de suite");
            Assert.That(pierres.NotesJouees, Is.EqualTo(1), "aucune note ne sonne à la prise");
            Assert.That(pierres.DerniereNotePrise, Is.True, "la note jouée n'est pas celle de la prise");
            LesPierresSontAllumeesSelon("après la prise", COUPS_LOURDS);

            PresserEquiper();
            Assert.That(pierres.Basculements, Is.EqualTo(2), "le bouton ne laisse pas la contrainte de la pierre");
            Assert.That(run.EstPrise(COUPS_LOURDS), Is.False);
            Assert.That(Relire(chemin).Contraintes, Is.Empty, "la contrainte laissée ne s'enregistre pas tout de suite");
            Assert.That(pierres.NotesJouees, Is.EqualTo(2), "aucune note ne sonne à l'abandon");
            Assert.That(pierres.DerniereNotePrise, Is.False, "la note jouée n'est pas celle de l'abandon");
            LesPierresSontAllumeesSelon("après l'abandon");
            Assert.That(combo.Valeur, Is.EqualTo(0), "le bouton des pierres nourrit le combo");
            Assert.That(controle.Automate.ChargeDeLUltime, Is.EqualTo(0), "le bouton des pierres charge l'ultime");

            controle.Placer(run.PlaceDeDepart);
            Physics.SyncTransforms();
            Assert.That(pierres.NomAPortee(), Is.Null);
            PresserEquiper();
            Assert.That(pierres.Basculements, Is.EqualTo(2), "le bouton hors de portée prend une contrainte");
            Assert.That(run.Contraintes, Is.Empty);
        }

        // Rouge d'abord : les pierres se retirent à l'image où la run part, et la run part avec la contrainte prise ; le héros
        // tombé, la relance les dresse de nouveau, allumées comme avant.
        [Test]
        public void LesPierresSeRetirentAuDepartEtReviennentALaRelanceAllumeesCommeAvant()
        {
            UtiliserUnFichierDuJoueur(Etat(1, COUPS_LOURDS));
            ImageDesPierres();
            LesPierresSontAllumeesSelon("avant le cercle", COUPS_LOURDS);

            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Assert.That(run.Partie, Is.True);
            Assert.That(pierres.Dressees, Is.False, "les pierres ne se retirent pas à l'image où la run part");
            Assert.That(pierres.GetComponentsInChildren<MeshRenderer>(false), Is.Empty, "une pierre se voit encore pendant la run");
            Assert.That(Noms(run.Run.Contraintes), Is.EqualTo(new[] { COUPS_LOURDS }), "la run ne part pas avec la contrainte prise");
            ImageDesPierres();
            Assert.That(pierres.Dressees, Is.False, "les pierres se dressent pendant la run");

            controle.Recevoir(controle.PointsDeVie);
            Image(atteint + PAS);
            relance.Relancer();
            ImageDesPierres();
            LesPierresSontAllumeesSelon("après la relance", COUPS_LOURDS);
        }

        // ------------------------------- la carte devant une pierre

        const string TOUCHES_DE_LA_CARTE = "B | F";

        // Les lignes de la carte à cette image : la carte est actualisée, puis son texte coupé par ligne.
        string[] LignesDeLaCarte()
        {
            carte.Actualiser();
            return carte.Texte.Split('\n');
        }

        // Le nom à l'écran et l'effet de chaque contrainte du jeu, écrits ici sans passer par `TextesDesContraintes` : le nom
        // sans tirets, les chiffres du fichier de run avec la virgule décimale.
        static readonly (string nom, string ecran, string effet)[] CARTES = {
            ("ennemis-endurcis", "ennemis endurcis", "vie des ennemis ×1,5"),
            (COUPS_LOURDS, "coups lourds", "+1 point par coup reçu"),
            (HALTE_SECHE, "halte seche", "la halte rend 2 points"),
            ("vagues-pressees", "vagues pressees", "délai des vagues ×0,5"),
        };

        // Rouge d'abord : avec une victoire, devant chacune des quatre pierres, la carte se montre et dit exactement ses
        // quatre lignes : le nom sans tirets, l'effet chiffré du fichier de run, « butin : 0 sur 3 » et « B | F : prendre ».
        // Le héros à sa place de départ n'a aucune pierre à portée : la carte est cachée et ne dit rien.
        [Test]
        public void DevantChaquePierreLaCarteDitSesQuatreLignes()
        {
            UtiliserUnFichierDuJoueur(Etat(1));
            Assert.That(run.Plan.LignesDuButin.Count, Is.EqualTo(3),"le fichier de run du jeu n'a pas trois lignes de butin : le test lit autre chose");
            ImageDesPierres();
            Assert.That(pierres.Noms, Is.EqualTo(CARTES.Select(c => c.nom).ToArray()), "les pierres ne sont pas les quatre contraintes du jeu : le test ne prouve rien");
            Assert.That(LignesDeLaCarte(), Is.EqualTo(new[] { "" }));
            Assert.That(carte.Visible, Is.False, "la carte se voit loin des pierres");
            Assert.That(carte.DevantUnePierre, Is.False);

            foreach (var (nom, ecran, effet) in CARTES)
            {
                AllerALaPierre(nom);
                var lignes = LignesDeLaCarte();
                Assert.That(carte.Visible, Is.True, "la carte ne se voit pas devant la pierre « " + nom + " »");
                Assert.That(carte.DevantUnePierre, Is.True, "la carte devant « " + nom + " » ne dit pas qu'elle décrit une pierre");
                Assert.That(carte.DevantLEtal, Is.False);
                Assert.That(lignes, Is.EqualTo(new[] { ecran, effet, "butin : 0 sur 3", TOUCHES_DE_LA_CARTE + " : prendre" }), "la carte devant « " + nom + " » ne dit pas ses quatre lignes");
            }

            controle.Placer(run.PlaceDeDepart);
            Physics.SyncTransforms();
            Assert.That(LignesDeLaCarte(), Is.EqualTo(new[] { "" }), "la carte reste montrée quand le héros s'éloigne des pierres");
            Assert.That(carte.Visible, Is.False);
        }

        // Rouge d'abord : sans victoire, aucune pierre n'est dressée : la carte reste cachée là où se tiendrait une pierre.
        [Test]
        public void SansVictoireLaCarteNeSeMontrePasOuSeTiendraitUnePierre()
        {
            UtiliserUnFichierDuJoueur(Etat(0));
            ImageDesPierres();
            Assert.That(pierres.Dressees, Is.False, "les pierres se dressent sans victoire : le test ne prouve rien");
            var depart = run.PlaceDeDepart;
            var places = PierresDesContraintes.Places(reglagesDeLaRun, depart, MarchandDeLaHalte.MilieuDesPortes(salle, depart), MarchandDeLaHalte.SolDe(salle), run.Plan.Contraintes.Count);
            controle.Placer(places[1] + Vector3.up);
            Physics.SyncTransforms();
            ImageDesPierres();
            Assert.That(LignesDeLaCarte(), Is.EqualTo(new[] { "" }));
            Assert.That(carte.Visible, Is.False, "la carte se voit sans victoire, où se tiendrait une pierre");
        }

        // Rouge d'abord : devant « coups lourds », le bouton prend la contrainte : la carte, restée montrée, dit « butin : 1 sur 3 »
        // et « B | F : laisser » à l'image suivante, sans s'être cachée ; la laisser la remet à « 0 sur 3 » et « prendre ». Devant une
        // autre pierre, la carte compte la contrainte déjà prise ; avec les quatre prises, le compte s'arrête à trois (le plan a trois
        // lignes de butin).
        [Test]
        public void LeBoutonRefaitLaCarteToutDeSuiteEtLeCompteSArreteALaDerniereLigne()
        {
            UtiliserUnFichierDuJoueur(Etat(1));
            ImageDesPierres();
            AllerALaPierre(COUPS_LOURDS);
            Assert.That(LignesDeLaCarte().Skip(2), Is.EqualTo(new[] { "butin : 0 sur 3", "B | F : prendre" }));

            Press(manette.buttonEast);
            ImageDesPierres();
            Assert.That(run.EstPrise(COUPS_LOURDS), Is.True, "le bouton n'a pas pris la contrainte : le test ne prouve rien");
            var prise = LignesDeLaCarte();
            Assert.That(carte.Visible, Is.True, "la carte se cache quand la contrainte est prise");
            Assert.That(prise, Is.EqualTo(new[] { "coups lourds", "+1 point par coup reçu", "butin : 1 sur 3", "B | F : laisser" }), "la carte ne se refait pas à l'image où la contrainte est prise");
            Release(manette.buttonEast);
            ImageDesPierres();

            AllerALaPierre(HALTE_SECHE);
            Assert.That(LignesDeLaCarte(), Is.EqualTo(new[] { "halte seche", "la halte rend 2 points", "butin : 1 sur 3", "B | F : prendre" }), "la carte d'une autre pierre ne compte pas la contrainte déjà prise");

            foreach (var (nom, _, _) in CARTES)
            {
                if (run.EstPrise(nom)) continue;
                AllerALaPierre(nom);
                PresserEquiper();
                Assert.That(run.EstPrise(nom), Is.True, "le bouton n'a pas pris « " + nom + " »");
            }
            Assert.That(run.Contraintes, Has.Count.EqualTo(4), "les quatre contraintes ne sont pas prises : le test ne prouve rien");
            AllerALaPierre(COUPS_LOURDS);
            Assert.That(LignesDeLaCarte().Skip(2), Is.EqualTo(new[] { "butin : 3 sur 3", "B | F : laisser" }), "le compte dépasse la dernière ligne de butin");

            PresserEquiper();
            Assert.That(run.EstPrise(COUPS_LOURDS), Is.False);
            Assert.That(LignesDeLaCarte().Skip(2), Is.EqualTo(new[] { "butin : 3 sur 3", "B | F : prendre" }), "la carte ne redit pas « prendre » après l'abandon, à trois contraintes encore prises");
        }

        // Rouge d'abord : devant une pierre, la carte se cache dès que les entrées du héros sont coupées (la pause) et revient
        // quand elles reviennent.
        [Test]
        public void LesEntreesCoupeesCachentLaCarteDUnePierre()
        {
            UtiliserUnFichierDuJoueur(Etat(1));
            ImageDesPierres();
            AllerALaPierre(COUPS_LOURDS);
            carte.Actualiser();
            Assert.That(carte.Visible, Is.True, "la carte ne se voit pas devant la pierre : le test ne prouve rien");
            controle.CouperLesEntrees(true);
            carte.Actualiser();
            Assert.That(carte.Visible, Is.False, "la carte reste montrée les entrées coupées");
            controle.CouperLesEntrees(false);
            carte.Actualiser();
            Assert.That(carte.Visible, Is.True, "la carte ne revient pas quand les entrées reviennent");
        }

        // ------------------------------- la pause

        // Une pause de l'essai, reliée comme celle de l'arène : l'horloge, le héros, le combo, l'équipement, les réglages du
        // butin et la run.
        EcranDuTemps PoserLaPause()
        {
            var pause = Poser(new GameObject("Pause d'essai")).AddComponent<EcranDuTemps>();
            pause.horloge = horloge;
            pause.heros = controle;
            pause.combo = combo;
            pause.equipement = equipement;
            pause.reglagesDuButin = reglagesDuButin;
            pause.run = run;
            pause.Quitter = () => { };
            return pause;
        }

        const string RANGEE_DES_DEUX = "Contraintes : coups lourds, halte seche";
        const string RANGEE_DES_QUATRE = "Contraintes : ennemis endurcis, coups lourds, halte seche, vagues pressees";

        // Le nombre de textes de la pause qui sont la rangée des contraintes : montrés, éteints ou non.
        static int Rangees(EcranDuTemps pause) => pause.Panneau.GetComponentsInChildren<UnityEngine.UI.Text>(true).Count(t => t.name == "Contraintes");

        // Rouge d'abord : sans contrainte, la pause n'a pas de rangée des contraintes (son objet est éteint, « Contraintes » est
        // absent du texte) et son panneau garde la hauteur qu'il aurait sans elle. Avec « coups lourds » et « halte seche » prises
        // avant le cercle, elle dit « Contraintes : coups lourds, halte seche », sur une seule rangée sous les emplacements, et le
        // panneau grandit d'une rangée de phrase et de l'écart qui la sépare. La run partie, la pause dit la même rangée : celle de
        // la run en cours.
        [Test]
        public void LaPauseDitLesContraintesSurUneRangeeEtNeLaMontrePasSansContrainte()
        {
            UtiliserUnFichierDuJoueur(Etat(0));
            var pause = PoserLaPause();
            pause.Ouvrir();
            Assert.That(pause.RangeeDesContraintes, Is.Not.Null, "la pause reliée à la run n'a pas de rangée des contraintes");
            Assert.That(pause.RangeeDesContraintes.gameObject.activeSelf, Is.False, "la rangée des contraintes est allumée sans contrainte");
            Assert.That(pause.Texte, Does.Not.Contain("Contraintes"), "la pause parle de contraintes sans contrainte");
            Assert.That(pause.Emplacements, Is.Not.Null, "la pause n'a pas ses emplacements : le test ne prouve rien");
            float sans = pause.Panneau.rectTransform.rect.height;
            Assert.That(sans, Is.GreaterThan(0), "le panneau n'a pas de hauteur : le test ne prouve rien");
            pause.Fermer();

            UtiliserUnFichierDuJoueur(Etat(1, COUPS_LOURDS, HALTE_SECHE));
            pause.Ouvrir();
            var rangee = pause.RangeeDesContraintes;
            Assert.That(rangee.gameObject.activeSelf, Is.True, "la rangée des contraintes est éteinte avec deux contraintes prises");
            Assert.That(rangee.text, Is.EqualTo(RANGEE_DES_DEUX));
            Assert.That(pause.Texte, Does.Contain(RANGEE_DES_DEUX), "le texte de la pause ne contient pas la rangée des contraintes");
            Assert.That(Rangees(pause), Is.EqualTo(1), "la pause n'a pas une seule rangée des contraintes");
            Assert.That(rangee.transform.GetSiblingIndex(), Is.EqualTo(pause.Emplacements.transform.GetSiblingIndex() + 1), "la rangée des contraintes n'est pas sous les emplacements");
            Assert.That(pause.Panneau.rectTransform.rect.height, Is.EqualTo(sans + temps.hauteurDUneRangeeDePhrase + temps.ecartEntreLesLignes).Within(0.5f),
                "le panneau ne grandit pas d'une rangée de phrase et de son écart");
            pause.Fermer();

            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Assert.That(run.Partie, Is.True);
            Assert.That(Noms(run.Run.Contraintes), Is.EqualTo(new[] { COUPS_LOURDS, HALTE_SECHE }), "la run ne part pas avec les deux contraintes : le test ne prouve rien");
            pause.Ouvrir();
            Assert.That(rangee.gameObject.activeSelf, Is.True, "la rangée des contraintes est éteinte pendant la run");
            Assert.That(rangee.text, Is.EqualTo(RANGEE_DES_DEUX), "la pause ne dit pas les contraintes de la run en cours");
            Assert.That(Rangees(pause), Is.EqualTo(1));
        }

        // Une pause sans run reliée n'a pas de rangée : son panneau garde sa hauteur.
        [Test]
        public void SansRunLaPauseNAPasDeRangeeDesContraintes()
        {
            UtiliserUnFichierDuJoueur(Etat(1, COUPS_LOURDS));
            var pause = PoserLaPause();
            pause.run = null;
            pause.Ouvrir();
            Assert.That(pause.RangeeDesContraintes, Is.Null, "la pause sans run a une rangée des contraintes");
            Assert.That(pause.Texte, Does.Not.Contain("Contraintes"));
            Assert.That(Rangees(pause), Is.EqualTo(0));
        }

        // Ce que la rangée des contraintes de `pause` fait de faux dans une toile de `toile` unités : elle n'est pas montrée, elle
        // ne réserve pas une rangée de phrase, son texte tient sur plus d'une rangée ou revient à la ligne, elle sort du panneau, ou
        // le panneau déborde la toile. Vide quand elle tient sur sa rangée.
        static List<string> FautesDeLaRangeeDesContraintes(EcranDuTemps pause, ReglagesDuTemps r, Vector2 toile)
        {
            var fautes = new List<string>();
            var rangee = pause.RangeeDesContraintes;
            if (rangee == null || !rangee.gameObject.activeInHierarchy)
            {
                fautes.Add("la rangée des contraintes n'est pas montrée : la preuve ne prouve rien");
                return fautes;
            }
            var cadre = pause.Panneau.rectTransform;
            UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(cadre);
            var panneau = cadre.rect;
            const float JEU = 0.5f;
            if (panneau.width > toile.x) fautes.Add("le panneau, large de " + panneau.width + ", déborde la toile, large de " + toile.x);
            if (panneau.height > toile.y) fautes.Add("le panneau, haut de " + panneau.height + ", déborde la toile, haute de " + toile.y);
            float reservee = r.hauteurDUneRangeeDePhrase;
            if (Mathf.Abs(rangee.rectTransform.rect.height - reservee) > JEU)
                fautes.Add("la rangée n'a pas la hauteur d'une rangée de phrase : " + rangee.rectTransform.rect.height + " au lieu de " + reservee);
            if (rangee.preferredHeight > reservee + JEU) fautes.Add("le texte tient sur plus d'une rangée (" + rangee.preferredHeight + " de haut pour " + reservee + ") : " + rangee.text);
            if (rangee.preferredWidth > rangee.rectTransform.rect.width) fautes.Add("le texte revient à la ligne (" + rangee.preferredWidth + " de large pour " + rangee.rectTransform.rect.width + ") : " + rangee.text);
            var coins = new Vector3[4];
            rangee.rectTransform.GetWorldCorners(coins);
            foreach (var coin in coins)
            {
                var dansLePanneau = (Vector2)cadre.InverseTransformPoint(coin);
                if (dansLePanneau.x < panneau.xMin - JEU || dansLePanneau.x > panneau.xMax + JEU || dansLePanneau.y < panneau.yMin - JEU || dansLePanneau.y > panneau.yMax + JEU)
                {
                    fautes.Add("la rangée sort du panneau " + panneau);
                    break;
                }
            }
            return fautes;
        }

        // Rouge d'abord : avec les quatre contraintes prises, la rangée des contraintes dit les quatre noms et tient sur une seule
        // rangée du panneau, sans retour à la ligne, et le panneau tient dans la toile, aux quatre tailles d'écran. Un texte trop
        // long sur la même rangée est vu, une rangée absente aussi.
        [TestCase(1280, 720, TestName = "LaRangeeDesQuatreContraintesTientSurUneRangee_1280x720")]
        [TestCase(1600, 900, TestName = "LaRangeeDesQuatreContraintesTientSurUneRangee_1600x900")]
        [TestCase(1920, 1080, TestName = "LaRangeeDesQuatreContraintesTientSurUneRangee_1920x1080")]
        [TestCase(1280, 800, TestName = "LaRangeeDesQuatreContraintesTientSurUneRangee_1280x800_SteamDeck")]
        public void LaRangeeDesQuatreContraintesTientSurUneSeuleRangeeDuPanneau(int largeur, int hauteur)
        {
            UtiliserUnFichierDuJoueur(Etat(1, CARTES.Select(c => c.nom).ToArray()));
            Assert.That(run.Contraintes, Has.Count.EqualTo(4), "les quatre contraintes ne sont pas prises : le test ne prouve rien");
            var pause = PoserLaPause();
            pause.Ouvrir();
            var rangee = pause.RangeeDesContraintes;
            Assert.That(rangee.text, Is.EqualTo(RANGEE_DES_QUATRE), "la rangée ne dit pas les quatre noms : le test ne prouve rien");
            var toile = new Vector2(largeur * temps.hauteurDeReference / hauteur, temps.hauteurDeReference);

            var fautes = FautesDeLaRangeeDesContraintes(pause, temps, toile);
            Assert.That(fautes, Is.Empty, "à " + largeur + " × " + hauteur + " :\n" + string.Join("\n", fautes));

            // Rouge : un texte plus long que la rangée revient à la ligne ou passe sur une deuxième rangée.
            rangee.text = RANGEE_DES_QUATRE + ", " + RANGEE_DES_QUATRE + ", " + RANGEE_DES_QUATRE;
            var trop = FautesDeLaRangeeDesContraintes(pause, temps, toile);
            Assert.That(trop.Any(f => f.Contains("revient à la ligne")), Is.True, "un texte trop long n'est pas vu :\n" + string.Join("\n", trop));
            Assert.That(trop.Any(f => f.Contains("plus d'une rangée")), Is.True, "un texte sur deux rangées n'est pas vu :\n" + string.Join("\n", trop));
            rangee.text = RANGEE_DES_QUATRE;

            // Rouge : une toile plus étroite que le panneau est vue, et une rangée éteinte n'est pas une preuve.
            var etroite = FautesDeLaRangeeDesContraintes(pause, temps, new Vector2(1, temps.hauteurDeReference));
            Assert.That(etroite.Any(f => f.Contains("déborde la toile")), Is.True, "un panneau plus large que la toile n'est pas vu");
            rangee.gameObject.SetActive(false);
            Assert.That(FautesDeLaRangeeDesContraintes(pause, temps, toile), Is.Not.Empty, "une rangée éteinte passe : le contrôle ne prouve rien");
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
