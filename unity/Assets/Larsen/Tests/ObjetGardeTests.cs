using System.Collections.Generic;
using System.IO;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Larsen.Tests
{
    // L'objet gardé, sur la scène de la run montée loin de l'arène, avec le fichier de run du jeu (`garde 1`) et ses objets.
    //   - Le héros tombé avec trois objets : la run choisit le plus rare, à rareté égale celui du premier emplacement ; le
    //     choix fait le tour de la rangée, n'accepte qu'un objet porté, et s'enregistre à chaque changement.
    //   - Après la relance, seule la case de l'objet gardé est pleine et la bourse est vide ; l'objet gardé rendu ne fait
    //     rien entendre : le plan des couches ne date aucun changement. La run suivante part en l'adoptant, sans rien dater
    //     non plus, et sa première salle donne un objet au moins rare.
    //   - Sans objet porté, rien n'est gardé.
    //   - Sur cinquante runs du cœur parties avec un objet gardé, aucun seuil ni aucun étal ne le pose ; un échantillon sans
    //     seuil échoue, et un gardé que l'un d'eux a posé est vu.
    public class ObjetGardeTests : RunEnSceneEnEssai
    {
        const int RUNS = 50;

        EcranDeMort mort;
        Gamepad manette;

        public override void Setup()
        {
            base.Setup();
            manette = InputSystem.AddDevice<Gamepad>();
            mort = Poser(new GameObject("Écran de mort d'essai")).AddComponent<EcranDeMort>();
            mort.horloge = horloge;
            mort.heros = controle;
            mort.combo = combo;
            mort.relance = relance;
            mort.run = run;
            mort.boss = boss;
            mort.reglagesDuButin = reglagesDuButin;
            mort.Entrees.Activer();
            fin.reglagesDuButin = reglagesDuButin;
        }

        // Une pression du bouton `bouton` de la manette, lue par l'écran de mort à cette image, puis relâchée à la suivante.
        void Presser(ButtonControl bouton)
        {
            Press(bouton);
            mort.JouerUneImage(IMAGE_S);
            Release(bouton);
            mort.JouerUneImage(IMAGE_S);
        }

        // Les objets que garde le fichier du joueur à `chemin`, relu par le cœur.
        IReadOnlyList<Objet> GardesDuFichier(string chemin)
        {
            Assert.That(File.Exists(chemin), Is.True, "le fichier du joueur n'est pas écrit : " + chemin);
            return EtatDuJoueur.Lire(File.ReadAllText(chemin), Butin).Gardes;
        }

        // La rangée de l'écran montre `noms`, dans cet ordre, chacun dans une case de la couleur de sa rareté et avec son
        // nom à l'écran, le cadre autour du seul objet `choisi`, et le compte du répertoire de la run.
        void LaRangeeMontre(RangeeDesObjetsGardes rangee, string[] noms, int choisi, string ou)
        {
            Assert.That(rangee, Is.Not.Null, ou + " : l'écran n'a pas de rangée");
            Assert.That(rangee.Visible, Is.True, ou + " : la rangée ne se voit pas");
            Assert.That(rangee.Objets.Select(o => o.Nom), Is.EqualTo(noms), ou + " : la rangée ne montre pas les objets portés, dans l'ordre des emplacements");
            Assert.That(rangee.IndiceDuChoix, Is.EqualTo(choisi), ou + " : le cadre n'est pas sur l'objet choisi");
            for (int i = 0; i < noms.Length; i++)
            {
                var objet = rangee.Objets[i];
                Assert.That(rangee.Cases[i].color, Is.EqualTo(reglagesDuButin.couleursDesRaretes[(int)objet.Rarete]), ou + " : la case de « " + objet.Nom + " » n'a pas la couleur de sa rareté");
                Assert.That(rangee.Cadres[i].enabled, Is.EqualTo(i == choisi), ou + " : le cadre de « " + objet.Nom + " »");
                Assert.That(rangee.Noms[i].text, Is.EqualTo(TextesDuButin.NomALEcran(objet)), ou);
            }
            Assert.That(rangee.Repertoire.gameObject.activeSelf, Is.True, ou + " : la ligne du répertoire ne se voit pas");
            Assert.That(rangee.Repertoire.text, Is.EqualTo(string.Format(RangeeDesObjetsGardes.PHRASE_DU_REPERTOIRE, run.Repertoire.Count, Butin.Objets.Count)),
                ou + " : la ligne du répertoire ne dit pas le compte de la run");
            Assert.That(rangee.Touches.gameObject.activeSelf, Is.EqualTo(noms.Length >= 2), ou + " : la ligne des touches du choix");
        }

        Objet Objet(string nom)
        {
            var objet = Butin.Trouver(nom);
            Assert.That(objet, Is.Not.Null, "le fichier d'objets du jeu n'a pas « " + nom + " »");
            return objet;
        }

        // Le héros porte ces objets, chacun à son emplacement, dans l'équipement de la run en cours.
        void Porter(params string[] noms)
        {
            foreach (var nom in noms)
            {
                var objet = Objet(nom);
                equipement.Echanger(objet.Emplacement, objet);
            }
            Assert.That(equipement.Equipement, Is.SameAs(run.Run.Equipement), "le héros ne porte pas l'équipement de la run");
        }

        void Tomber()
        {
            controle.Recevoir(controle.PointsDeVie);
            Assert.That(controle.Tombe, Is.True);
            Image(atteint + PAS);
        }

        // Rouge d'abord : tombé avec un commun, un rare et un légendaire, le héros se voit proposer les trois, dans l'ordre des
        // emplacements, et la run choisit le légendaire à l'image de la chute, enregistré tout de suite. Le choix fait le tour
        // de la rangée dans les deux sens, refuse un objet que le héros ne porte pas, et chaque changement s'enregistre.
        // Après la relance, seule la case du rare choisi est pleine, la bourse est vide, et l'objet gardé rendu ne fait rien
        // entendre : le plan des couches ne date aucun changement, et ne veut que la première couche.
        [Test]
        public void TombeAvecTroisObjetsLaRunChoisitLePlusRareEtLaRelanceNeRendQueLui()
        {
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Porter("masse-de-ferraille", "broigne-a-fusibles", "oeil-du-haut-parleur");
            Image(atteint + PAS);
            Assert.That(run.ObjetsDeLaFin, Is.Empty, "le héros debout a déjà des objets de fin");
            Assert.That(run.FinNotee || run.Choix != null, Is.False, "la fin est notée avant la chute");

            Tomber();
            Assert.That(run.ObjetsDeLaFin.Select(o => o.Nom), Is.EqualTo(new[] { "masse-de-ferraille", "broigne-a-fusibles", "oeil-du-haut-parleur" }),
                "les objets de la fin ne sont pas ceux que le héros porte, dans l'ordre des emplacements");
            Assert.That(run.FinNotee, Is.True, "la chute ne note pas la fin à son image");
            Assert.That(run.Choix, Is.SameAs(Objet("oeil-du-haut-parleur")), "la run ne choisit pas le plus rare");
            Assert.That(run.EtatDuJoueurLu.Gardes, Is.EqualTo(new[] { run.Choix }), "le choix ne s'enregistre pas à la chute");

            Assert.That(run.ChangerLeChoix(1), Is.True);
            Assert.That(run.Choix, Is.SameAs(Objet("masse-de-ferraille")), "la droite depuis le dernier objet ne revient pas au premier");
            Assert.That(run.ChangerLeChoix(1), Is.True);
            Assert.That(run.Choix, Is.SameAs(Objet("broigne-a-fusibles")), "la droite ne passe pas à l'objet suivant");
            Assert.That(run.ChangerLeChoix(-1), Is.True);
            Assert.That(run.Choix, Is.SameAs(Objet("masse-de-ferraille")), "la gauche ne revient pas à l'objet précédent");
            Assert.That(run.EtatDuJoueurLu.Gardes, Is.EqualTo(new[] { Objet("masse-de-ferraille") }), "le choix changé ne s'enregistre pas");
            Assert.That(run.ChangerLeChoix(1), Is.True);
            Assert.That(run.Choisir(Objet("lance-a-bobine")), Is.False, "un objet que le héros ne porte pas est choisi");
            var garde = Objet("broigne-a-fusibles");
            Assert.That(run.Choix, Is.SameAs(garde), "un choix refusé change le choix");
            Assert.That(run.EtatDuJoueurLu.Gardes, Is.EqualTo(new[] { garde }));

            var changementsAvant = horloge.PlanDesCouches.Changements.ToList();
            relance.Relancer();
            Image(atteint + PAS);
            Assert.That(run.Partie, Is.False, "la relance garde la run");
            Assert.That(run.Cuivre, Is.EqualTo(0), "la relance ne vide pas la bourse");
            Assert.That(bourse.Ecrit, Is.EqualTo("0 cuivre"));
            SeulLeGardeEstPorte(garde, "après la relance");
            Assert.That(run.EtatDuJoueurLu.Gardes, Is.EqualTo(new[] { garde }), "l'état de la run suivante ne garde pas l'objet choisi");
            Assert.That(run.Choix, Is.Null, "le choix survit à la relance");
            Assert.That(horloge.PlanDesCouches.Changements, Is.EqualTo(changementsAvant), "l'objet gardé rendu fait dater un changement de couches");
            Assert.That(horloge.PlanDesCouches.CouchesVoulues, Is.EqualTo(1), "l'objet gardé rendu fait vouloir plus que la première couche");
        }

        // À rareté égale, la run choisit l'objet du premier emplacement : deux communs, l'arme et l'armure, donnent l'arme.
        [Test]
        public void ARareteEgaleLaRunChoisitLObjetDuPremierEmplacement()
        {
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Porter("gilet-de-cuir-brut", "masse-de-ferraille");
            Tomber();
            Assert.That(run.Choix, Is.SameAs(Objet("masse-de-ferraille")), "à rareté égale, la run ne choisit pas l'objet du premier emplacement");
            relance.Relancer();
            SeulLeGardeEstPorte(Objet("masse-de-ferraille"), "après la relance");
        }

        // Rouge d'abord : la run suivante part en adoptant l'objet gardé, sans rien faire entendre : le héros porte le même
        // objet, dans l'équipement de la nouvelle run, et le plan des couches ne date aucun changement de plus. Sa première
        // salle nettoyée donne un objet au moins rare, qui n'est pas l'objet gardé.
        [Test]
        public void LaRunSuivantePartEnAdoptantLObjetGardeSansRienFaireEntendre()
        {
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Porter("lance-a-bobine", "gilet-de-cuir-brut");
            Tomber();
            var garde = Objet("lance-a-bobine");
            Assert.That(run.Choix, Is.SameAs(garde));
            relance.Relancer();
            Image(atteint + PAS);
            SeulLeGardeEstPorte(garde, "après la relance");
            var changements = horloge.PlanDesCouches.Changements.ToList();
            Assert.That(horloge.PlanDesCouches.CouchesVoulues, Is.EqualTo(1), "l'objet gardé rendu fait vouloir plus que la première couche");
            var avant = equipement.Equipement;

            EntrerDansLeCercle(System.Math.Floor(atteint) + 1);
            Assert.That(run.Departs, Is.EqualTo(2));
            Assert.That(run.Run.EtatDeDepart.Gardes, Is.EqualTo(new[] { garde }), "la run suivante ne part pas de l'objet gardé");
            Assert.That(equipement.Equipement, Is.Not.SameAs(avant), "le héros n'adopte pas l'équipement de la run");
            Assert.That(equipement.Equipement, Is.SameAs(run.Run.Equipement));
            SeulLeGardeEstPorte(garde, "au départ de la run suivante");
            Assert.That(horloge.PlanDesCouches.Changements, Is.EqualTo(changements), "la run qui part en adoptant l'objet gardé fait dater un changement de couches");
            Assert.That(horloge.PlanDesCouches.CouchesVoulues, Is.EqualTo(1), "la run qui part en adoptant l'objet gardé fait vouloir plus que la première couche");

            Nettoyer();
            Assert.That(seuil.AuSol, Is.Not.Null, "la première salle ne donne rien");
            Assert.That((int)seuil.AuSol.Rarete, Is.GreaterThanOrEqualTo((int)Rarete.Rare), "la première salle ne donne pas un objet au moins rare : " + seuil.AuSol.Nom);
            Assert.That(seuil.AuSol, Is.Not.SameAs(garde), "la première salle donne l'objet gardé");
        }

        // Sans objet porté, la chute ne propose rien et ne garde rien : la relance vide toutes les cases.
        [Test]
        public void SansObjetPorteRienNEstGarde()
        {
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Assert.That(equipement.Equipement.Portes, Is.Empty, "le héros porte déjà un objet : le test ne prouve rien");
            Tomber();
            Assert.That(run.FinNotee, Is.True);
            Assert.That(run.ObjetsDeLaFin, Is.Empty, "le héros sans objet a des objets de fin");
            Assert.That(run.Choix, Is.Null, "un objet est choisi sans objet porté");
            Assert.That(run.EtatDuJoueurLu.Gardes, Is.Empty);
            Assert.That(run.ChangerLeChoix(1), Is.False, "le choix change sans objet porté");
            relance.Relancer();
            SeulLeGardeEstPorte(null, "après la relance sans objet porté");
            Assert.That(run.EtatDuJoueurLu.Gardes, Is.Empty, "un objet est gardé sans objet porté");
        }

        // ------------------------------- l'écran de mort et l'écran de fin

        // Rouge d'abord : tombé avec un commun, un rare et un légendaire, l'écran de mort montre les trois dans l'ordre des
        // emplacements et entoure le légendaire. Dès l'ouverture, avant le délai, la croix à droite entoure le suivant (la
        // rangée fait le tour) sans relancer, et le fichier du joueur le garde aussitôt : quitter à cet instant le garderait.
        // Le délai passé, le bouton du bas relance, et seul l'objet choisi revient.
        [Test]
        public void LEcranDeMortChoisitLePlusRareEtDroitePuisValiderGardeLeSuivant()
        {
            string chemin = UtiliserUnFichierDuJoueur(null);
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Porter("masse-de-ferraille", "broigne-a-fusibles", "oeil-du-haut-parleur");
            controle.Recevoir(controle.PointsDeVie);
            Assert.That(controle.Tombe, Is.True);
            mort.Avancer(0, false, false);
            Assert.That(mort.Ouvert, Is.True, "l'écran de mort ne s'ouvre pas à la chute");
            var noms = new[] { "masse-de-ferraille", "broigne-a-fusibles", "oeil-du-haut-parleur" };
            LaRangeeMontre(mort.Rangee, noms, 2, "à l'ouverture");
            Assert.That(run.Choix, Is.SameAs(Objet("oeil-du-haut-parleur")), "l'écran ne choisit pas le plus rare");
            Assert.That(GardesDuFichier(chemin), Is.EqualTo(new[] { run.Choix }), "le choix de l'ouverture ne s'enregistre pas");
            Assert.That(mort.RelancePossible, Is.False, "le délai est déjà passé : le choix pendant le délai n'est pas éprouvé");

            Presser(manette.dpad.right);
            Assert.That(relance.Relances, Is.Zero, "la croix relance");
            Assert.That(mort.RelancePossible, Is.False, "le délai est passé pendant le choix : le choix pendant le délai n'est pas éprouvé");
            var garde = Objet("masse-de-ferraille");
            LaRangeeMontre(mort.Rangee, noms, 0, "après la droite");
            Assert.That(run.Choix, Is.SameAs(garde), "la droite depuis le dernier objet ne revient pas au premier");
            Assert.That(GardesDuFichier(chemin), Is.EqualTo(new[] { garde }), "quitter depuis l'écran ne garderait pas l'objet choisi");
            Presser(manette.dpad.left);
            LaRangeeMontre(mort.Rangee, noms, 2, "après la gauche");
            Presser(manette.dpad.right);
            LaRangeeMontre(mort.Rangee, noms, 0, "après la droite, de nouveau");

            mort.Avancer(reglages.delaiAvantLaRelance, false, false);
            Assert.That(mort.RelancePossible, Is.True, "le délai passé, le geste n'est pas lu");
            Presser(manette.buttonSouth);
            Assert.That(relance.Relances, Is.EqualTo(1), "le bouton du bas ne relance pas");
            Assert.That(mort.Ouvert, Is.False, "l'écran de mort reste ouvert après la relance");
            SeulLeGardeEstPorte(garde, "après la relance");
            Assert.That(GardesDuFichier(chemin), Is.EqualTo(new[] { garde }), "le fichier ne garde pas l'objet choisi après la relance");
        }

        // Sans objet porté, l'écran de mort est celui d'une run sans objet gardé : ni rangée, ni répertoire, ni choix, et la
        // croix ne change rien.
        [Test]
        public void SansObjetPorteLEcranDeMortNAPasDeRangee()
        {
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Assert.That(equipement.Equipement.Portes, Is.Empty, "le héros porte déjà un objet : le test ne prouve rien");
            controle.Recevoir(controle.PointsDeVie);
            mort.Avancer(0, false, false);
            Assert.That(mort.Ouvert, Is.True);
            Assert.That(mort.Rangee, Is.Not.Null, "l'écran n'a pas fabriqué sa rangée : le test ne prouve rien");
            Assert.That(mort.Rangee.Visible, Is.False, "la rangée se voit sans objet porté");
            Assert.That(mort.Rangee.Repertoire.gameObject.activeSelf || mort.Rangee.Touches.gameObject.activeSelf, Is.False, "une ligne de la rangée se voit sans objet porté");
            Presser(manette.dpad.right);
            Assert.That(run.Choix, Is.Null, "la croix choisit un objet sans objet porté");
            Assert.That(mort.Rangee.Visible, Is.False);
        }

        // Face au boss affronté par son cercle, sans run, l'écran de mort n'a pas de rangée, même quand le héros porte l'objet
        // gardé d'une run d'avant ; la relance le lui rend.
        [Test]
        public void AuBossSansRunLEcranDeMortNAPasDeRangee()
        {
            UtiliserUnFichierDuJoueur("garde lance-a-bobine\n");
            var lance = Objet("lance-a-bobine");
            Assert.That(equipement.Porte(lance.Emplacement), Is.SameAs(lance), "l'objet gardé n'est pas porté avant le cercle : le test ne prouve rien");
            Assert.That(boss.Engager(), Is.True, "le boss ne s'engage pas par son cercle");
            Assert.That(run.Partie, Is.False, "une run est partie : le boss n'est pas affronté sans run");
            controle.Recevoir(controle.PointsDeVie, boss.Reglages.nomALEcran);
            mort.Avancer(0, false, false);
            Assert.That(mort.Ouvert, Is.True);
            Assert.That(mort.RepartSansRun, Is.True, "l'écran ne voit pas le boss affronté sans run");
            Assert.That(mort.Rangee.Visible, Is.False, "la rangée se voit face au boss affronté sans run");
            Assert.That(run.ObjetsDeLaFin, Is.Empty);
            Assert.That(run.Choix, Is.Null);
            mort.Avancer(reglages.delaiAvantLaRelance, false, false);
            mort.Avancer(IMAGE_S, true, true);
            Assert.That(relance.Relances, Is.EqualTo(1), "le geste ne repart pas");
            SeulLeGardeEstPorte(lance, "après la relance face au boss sans run");
        }

        // La run finie, l'écran de fin montre la rangée des objets portés, le plus rare entouré ; la droite change le choix
        // avant le délai, et le geste repart avec seul l'objet choisi.
        [Test]
        public void LEcranDeFinMontreLaRangeeEtSaDroiteChangeLObjetGarde()
        {
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Porter("lance-a-bobine", "gilet-de-cuir-brut");
            FinirLaRunParLeCoeur();
            Assert.That(fin.Ouvert, Is.True, "l'écran de fin ne s'ouvre pas");
            var noms = new[] { "lance-a-bobine", "gilet-de-cuir-brut" };
            LaRangeeMontre(fin.Rangee, noms, 0, "à la fin");
            fin.Avancer(IMAGE_S, false, false, 1);
            Assert.That(relance.Relances, Is.Zero);
            LaRangeeMontre(fin.Rangee, noms, 1, "après la droite");
            fin.Avancer(reglages.delaiAvantLaRelance, false, false);
            fin.Avancer(IMAGE_S, true, true);
            Assert.That(relance.Relances, Is.EqualTo(1), "le geste ne repart pas");
            SeulLeGardeEstPorte(Objet("gilet-de-cuir-brut"), "après la fin");
        }

        // Les fautes de runs parties chacune avec son objet gardé : un seuil qui le pose, un étal qui le dresse, une run qui
        // ne part pas en le portant, et un échantillon où aucun seuil n'a posé d'objet. Rend aussi les seuils comptés.
        static List<string> FautesDuGarde(IEnumerable<(RecitDeRun recit, Objet garde)> runs, out int seuils)
        {
            var fautes = new List<string>();
            seuils = 0;
            foreach (var (recit, garde) in runs)
            {
                string ou = "graine " + recit.Graine + ", gardé " + garde.Nom;
                if (recit.GardesAuDepart.Count != 1 || !ReferenceEquals(recit.GardesAuDepart[0], garde)) fautes.Add(ou + " : la run ne part pas en le portant");
                foreach (var salle in recit.Salles)
                {
                    if (salle.Donne == null) continue;
                    seuils++;
                    if (ReferenceEquals(salle.Donne, garde)) fautes.Add(ou + " : le seuil de " + salle.Nom + " le pose");
                }
                foreach (var halte in recit.Haltes)
                    foreach (var place in halte.Etal)
                        if (ReferenceEquals(place.Objet, garde)) fautes.Add(ou + " : l'étal de la halte après la série " + (halte.ApresSerie + 1) + " le dresse");
            }
            if (seuils == 0) fautes.Add("aucun seuil n'a posé d'objet : l'échantillon ne prouve rien");
            return fautes;
        }

        // Rouge d'abord : cinquante runs du cœur, chacune partie avec un objet de départ gardé (tour à tour chacun des neuf),
        // jouées au bout : aucun seuil ni aucun étal ne pose l'objet gardé. Un échantillon vide échoue, et le même contrôle
        // voit un gardé qu'un seuil a posé.
        [Test]
        public void SurCinquanteRunsPartiesAvecLuiAucunSeuilNiEtalNePoseLObjetGarde()
        {
            var plan = run.Plan;
            Assert.That(plan, Is.Not.Null, "le fichier de run du jeu est refusé : " + run.Refus);
            Assert.That(plan.Garde, Is.EqualTo(1));
            var runs = new List<(RecitDeRun, Objet)>();
            for (int g = 1; g <= RUNS; g++)
            {
                var garde = Butin.Depart[g % Butin.Depart.Count];
                var etat = new EtatDuJoueur(Butin, Butin.Depart, new[] { garde });
                runs.Add((JoueurDeRun.Jouer(plan, Butin, (ulong)g, etat), garde));
            }
            var fautes = FautesDuGarde(runs, out int seuils);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
            Assert.That(seuils, Is.GreaterThan(RUNS), "peu de seuils ont posé un objet : l'échantillon ne prouve rien");
            Assert.That(runs.Sum(r => r.Item1.Haltes.Count), Is.GreaterThan(0), "aucune halte : les étals ne sont pas éprouvés");

            Assert.That(FautesDuGarde(new List<(RecitDeRun, Objet)>(), out _), Has.Some.Contain("aucun seuil"), "un échantillon vide passe le contrôle");
            var (recit, _) = runs.First(r => r.Item1.Salles.Any(s => s.Donne != null));
            var pose = recit.Salles.First(s => s.Donne != null).Donne;
            Assert.That(FautesDuGarde(new[] { (recit, pose) }, out _), Is.Not.Empty, "un gardé posé par un seuil n'est pas vu");
        }
    }
}
