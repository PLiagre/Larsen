using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;

namespace Larsen.Tests
{
    // L'objet gardé, sur la scène de la run montée loin de l'arène, avec le fichier de run du jeu (`garde 1`) et ses objets.
    //   - Le héros tombé avec trois objets : la run choisit le plus rare, à rareté égale celui du premier emplacement ; le
    //     choix fait le tour de la rangée, n'accepte qu'un objet porté, et s'enregistre à chaque changement.
    //   - Après la relance, seule la case de l'objet gardé est pleine, la bourse est vide, le plafond des couches vaut les
    //     couches sans objet plus les siennes et son aperçu joue ; la run suivante part en l'adoptant, sans couper l'aperçu,
    //     et sa première salle donne un objet au moins rare.
    //   - Sans objet porté, rien n'est gardé.
    //   - Sur cinquante runs du cœur parties avec un objet gardé, aucun seuil ni aucun étal ne le pose ; un échantillon sans
    //     seuil échoue, et un gardé que l'un d'eux a posé est vu.
    public class ObjetGardeTests : RunEnSceneEnEssai
    {
        const int RUNS = 50;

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
        // Après la relance, seule la case du rare choisi est pleine, la bourse est vide, le plafond vaut 3 et l'aperçu joue.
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

            relance.Relancer();
            Image(atteint + PAS);
            Assert.That(run.Partie, Is.False, "la relance garde la run");
            Assert.That(run.Cuivre, Is.EqualTo(0), "la relance ne vide pas la bourse");
            Assert.That(bourse.Ecrit, Is.EqualTo("0 cuivre"));
            SeulLeGardeEstPorte(garde, "après la relance");
            Assert.That(combo.Plafond, Is.EqualTo(Butin.CouchesSansObjet + 1), "le plafond ne vaut pas 2 plus la couche du rare gardé");
            Assert.That(run.EtatDuJoueurLu.Gardes, Is.EqualTo(new[] { garde }), "l'état de la run suivante ne garde pas l'objet choisi");
            Assert.That(run.Choix, Is.Null, "le choix survit à la relance");
            Assert.That(combo.Apercu, Is.Not.Null, "l'objet gardé rendu ne fait pas entendre son aperçu");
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

        // Rouge d'abord : la run suivante part en adoptant l'objet gardé, sans couper son aperçu : le héros porte le même
        // objet, dans l'équipement de la nouvelle run, au même plafond. Sa première salle nettoyée donne un objet au moins
        // rare, qui n'est pas l'objet gardé.
        [Test]
        public void LaRunSuivantePartEnAdoptantLObjetGardeSansCouperSonApercu()
        {
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Porter("lance-a-bobine", "gilet-de-cuir-brut");
            Tomber();
            var garde = Objet("lance-a-bobine");
            Assert.That(run.Choix, Is.SameAs(garde));
            relance.Relancer();
            Image(atteint + PAS);
            SeulLeGardeEstPorte(garde, "après la relance");
            var apercu = combo.Apercu;
            Assert.That(apercu, Is.Not.Null, "l'objet gardé rendu ne fait pas entendre son aperçu : le test ne prouve rien");
            var avant = equipement.Equipement;

            EntrerDansLeCercle(System.Math.Floor(atteint) + 1);
            Assert.That(run.Departs, Is.EqualTo(2));
            Assert.That(run.Run.EtatDeDepart.Gardes, Is.EqualTo(new[] { garde }), "la run suivante ne part pas de l'objet gardé");
            Assert.That(equipement.Equipement, Is.Not.SameAs(avant), "le héros n'adopte pas l'équipement de la run");
            Assert.That(equipement.Equipement, Is.SameAs(run.Run.Equipement));
            SeulLeGardeEstPorte(garde, "au départ de la run suivante");
            Assert.That(combo.Apercu, Is.SameAs(apercu), "la run qui part en adoptant l'objet gardé coupe son aperçu");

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
