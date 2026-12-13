using System;
using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Larsen.Tests
{
    // Le marchand de la halte, sur la scène d'essai de la run : le héros joue la première série, entre dans la halte, et
    // va devant les objets de l'étal. La bourse est posée par le test, au cuivre près, dans la bourse du cœur.
    //   - L'étal montre les objets que le cœur a tirés, un par emplacement, non portés, au prix de leur rareté lu dans le
    //     fichier de run, en rang devant la place de départ, du côté des portes ; rien avant la halte ni après sa porte.
    //   - Un achat retire de la bourse le prix du fichier, équipe l'objet, laisse l'ancien sur l'étal et fait sonner la note
    //     de sa rareté ; il ne change ni le combo, ni son érosion, ni l'intensité, ni les couches, ni l'ultime.
    //   - Sans assez de cuivre, le bouton ne change ni la bourse, ni l'équipement, ni l'étal, et rien ne sonne.
    //   - Le même bouton défait l'achat et rend le prix et l'ancien objet ; la porte passée, plus aucune reprise.
    //   - Le bouton d'équipement, par les vraies entrées, achète puis rend ; tenu, il ne refait rien.
    //   - À intensité nulle, l'achat ne fait dater aucun changement de couches : le plan ne veut que la première couche.
    //   - La carte du butin se montre devant une place de l'étal, avec le prix du fichier sous la première ligne, puis ce que
    //     la reprise rend après un achat ; elle se cache hors de portée, entrées coupées et après la porte.
    public class MarchandTests : RunEnSceneEnEssai
    {
        // Le cuivre en plus du prix qu'on donne à la bourse quand l'achat doit passer : la bourse après l'achat n'est pas vide.
        const int CUIVRE_EN_PLUS = 7;
        // La part de mesure où l'achat tombe, pour qu'il ne soit pas sur un début de mesure.
        const double MILIEU_DE_MESURE = 1.0 / 3;
        Gamepad manette;

        public override void Setup()
        {
            base.Setup();
            manette = InputSystem.AddDevice<Gamepad>();
        }

        Etal Etal => run.Run.Etal;
        CouchesDuMorceau Plan => horloge.PlanDesCouches;

        // La première série jouée, puis la halte ; avec `monterLeCombo`, trois gestes justes dans la dernière salle de la
        // série, pour entrer dans la halte avec un combo et un ultime chargé.
        void AllerALaHalte(bool monterLeCombo)
        {
            AllerJusquALaPorteDeLaHalte();
            Assert.That(marchand.Pose, Is.False, "l'étal se montre avant la halte");
            if (monterLeCombo)
            {
                long premier = (long)Math.Ceiling(atteint) + 1;
                GestesJustes(GESTES, premier);
                Image(premier + GESTES - 0.5);
            }
            EntrerDansLaHalte();
            Image(atteint + PAS);
            Assert.That(marchand.Pose, Is.True, "l'étal ne se montre pas à la halte");
            Assert.That(marchand.Emplacements, Is.Not.Empty, "l'étal n'a aucun objet : le test ne prouve rien");
        }

        // La bourse du cœur vaut exactement `cuivre`.
        void DonnerLaBourse(int cuivre)
        {
            run.Run.Bourse.Vider();
            run.Run.Bourse.Ajouter(cuivre);
            Assert.That(run.Cuivre, Is.EqualTo(cuivre));
        }

        // Le prix d'un objet de cette rareté, lu dans le fichier de run du jeu par le cœur.
        int PrixDuFichier(Rarete rarete) => PlanDeRun.Lire(run.fichier.text).Prix(rarete);

        // Rouge d'abord : à la halte, l'étal montre un objet par emplacement que le cœur a tiré, dans l'ordre des
        // emplacements, aucun porté, chacun au prix de sa rareté lu dans le fichier, teint de sa rareté. Les places sont en
        // rang, à `distanceDeLEtal` devant la place de départ vers les portes, à `ecartEntreLesObjetsDeLEtal` l'une de
        // l'autre, sur un plateau ; le héros à sa place de départ n'en a aucune à portée. Le prix de chaque rareté est l'un
        // des trois du fichier.
        [Test]
        public void LEtalMontreLesObjetsDuCoeurAuPrixDuFichierDevantLesPortes()
        {
            AllerALaHalte(false);
            var attendus = Etal.Butin.Emplacements.Where(e => Etal.AVendre(e) != null).ToList();
            Assert.That(marchand.Emplacements, Is.EqualTo(attendus), "l'étal ne montre pas les objets du cœur, dans l'ordre des emplacements");
            Assert.That(Enum.GetValues(typeof(Rarete)).Cast<Rarete>().Select(PrixDuFichier), Is.EqualTo(new[] { 20, 45, 90 }),
                "les prix du fichier de run du jeu ne sont pas 20, 45 et 90 : docs/REGLES.md dit autre chose");

            var depart = run.PlaceDeDepart;
            var milieuDesPortes = (porte.transform.position + secondePorte.transform.position) / 2;
            var versLesPortes = milieuDesPortes - depart;
            versLesPortes.y = 0;
            versLesPortes.Normalize();
            var positions = attendus.Select(marchand.PositionDe).ToList();
            var milieu = positions.Aggregate(Vector3.zero, (a, b) => a + b) / positions.Count;
            var aPlat = milieu - depart;
            aPlat.y = 0;
            Assert.That(Vector3.Dot(aPlat, versLesPortes), Is.EqualTo(reglagesDeLaRun.distanceDeLEtal).Within(1e-3), "l'étal n'est pas à sa distance devant la place de départ, vers les portes");
            Assert.That(Vector3.Cross(aPlat, versLesPortes).magnitude, Is.EqualTo(0).Within(1e-3), "l'étal n'est pas en face des portes");
            for (int i = 1; i < positions.Count; i++)
            {
                Assert.That(Vector3.Distance(positions[i], positions[i - 1]), Is.EqualTo(reglagesDeLaRun.ecartEntreLesObjetsDeLEtal).Within(1e-3), "deux objets de l'étal ne sont pas à leur écart");
                Assert.That(Vector3.Dot(positions[i] - positions[i - 1], versLesPortes), Is.EqualTo(0).Within(1e-3), "les objets de l'étal ne sont pas en rang face aux portes");
            }

            foreach (var emplacement in attendus)
            {
                var objet = Etal.AVendre(emplacement);
                Assert.That(marchand.ObjetDe(emplacement), Is.SameAs(objet), "la place de « " + emplacement + " » ne montre pas l'objet du cœur");
                Assert.That(equipement.Equipement.Contient(objet), Is.False, "l'étal vend un objet porté");
                Assert.That(marchand.PrixDe(emplacement), Is.EqualTo(PrixDuFichier(objet.Rarete)), "le prix de « " + emplacement + " » n'est pas celui de sa rareté dans le fichier");
                Assert.That(marchand.FormeVisible(emplacement), Is.True, "la forme de « " + emplacement + " » ne se voit pas");
                var forme = marchand.FormeDe(emplacement);
                Assert.That(Vector3.Distance(forme.transform.position, marchand.PositionDe(emplacement) + Vector3.up * reglagesDuButin.hauteurDeLObjet), Is.LessThan(1e-3), "la forme n'est pas sur sa place");
                var bloc = new MaterialPropertyBlock();
                forme.GetComponent<MeshRenderer>().GetPropertyBlock(bloc);
                // La couleur relue du bloc repasse par l'espace de couleur linéaire : elle se compare au millième près, ce
                // qui sépare toujours deux raretés.
                var lue = (Vector4)bloc.GetColor("_BaseColor");
                var attendue = (Vector4)seuil.CouleurDe(objet.Rarete);
                Assert.That(Vector4.Distance(lue, attendue), Is.LessThan(1e-3f), "la forme de « " + emplacement + " » n'a pas la couleur de sa rareté : " + lue + " au lieu de " + attendue);
            }
            Assert.That(marchand.PlateauVisible, Is.True, "le plateau de l'étal ne se voit pas");
            controle.Placer(depart);
            Physics.SyncTransforms();
            Assert.That(marchand.EmplacementAPortee(), Is.Null, "le héros à sa place de départ a un objet de l'étal à portée");
        }

        // Rouge d'abord : un achat retire de la bourse le prix du fichier, équipe l'objet, laisse l'ancien sur l'étal (rien
        // s'il n'y en avait pas) et fait sonner la note de sa rareté. Ni le combo, ni ses temps avant l'érosion, ni l'ultime
        // ne bougent.
        [Test]
        public void UnAchatPaieLePrixDuFichierEquipeEtLaisseLAncienSurLEtal()
        {
            AllerALaHalte(true);
            string emplacement = marchand.Emplacements[0];
            var objet = Etal.AVendre(emplacement);
            int prix = PrixDuFichier(objet.Rarete);
            DonnerLaBourse(prix + CUIVRE_EN_PLUS);
            var ancien = equipement.Porte(emplacement);
            int valeur = combo.Valeur;
            int restants = combo.TempsAvantLErosion;
            int ultime = controle.Automate.ChargeDeLUltime;
            int intensite = combo.Intensite.Valeur;
            var changements = Plan.Changements.ToList();
            int notes = seuil.NotesJouees;
            Assert.That(valeur, Is.GreaterThan(0), "le combo est nul : le test ne prouve rien");
            Assert.That(ultime, Is.GreaterThan(0), "l'ultime est vide : le test ne prouve rien");

            AllerA(emplacement);
            Assert.That(marchand.Echanger(), Is.True, "l'achat n'a pas lieu");
            Assert.That(run.Cuivre, Is.EqualTo(CUIVRE_EN_PLUS), "la bourse ne paie pas le prix du fichier");
            Assert.That(equipement.Porte(emplacement), Is.SameAs(objet), "l'objet acheté n'est pas équipé");
            Assert.That(marchand.Achete(emplacement), Is.True);
            Assert.That(marchand.ObjetDe(emplacement), Is.SameAs(ancien), "l'ancien objet ne prend pas la place de l'achat sur l'étal");
            Assert.That(marchand.FormeVisible(emplacement), Is.EqualTo(ancien != null), "la place montre autre chose que l'ancien objet");
            Assert.That(marchand.PrixDe(emplacement), Is.EqualTo(prix), "la place ne dit plus le prix que la reprise rend");
            Assert.That(seuil.NotesJouees, Is.EqualTo(notes + 1), "l'achat ne fait pas sonner de note");
            Assert.That(seuil.DerniereNote, Is.EqualTo(objet.Rarete), "la note n'est pas celle de la rareté de l'objet acheté");
            Assert.That(combo.Intensite.Valeur, Is.EqualTo(intensite), "l'achat change l'intensité");
            Assert.That(Plan.Changements, Is.EqualTo(changements), "l'achat fait dater un changement de couches");
            Assert.That(combo.Valeur, Is.EqualTo(valeur), "l'achat change le combo");
            Assert.That(combo.TempsAvantLErosion, Is.EqualTo(restants), "l'achat change l'érosion du combo");
            Assert.That(controle.Automate.ChargeDeLUltime, Is.EqualTo(ultime), "l'achat charge ou vide l'ultime");

            Image(atteint + PAS);
            Assert.That(bourse.Ecrit, Is.EqualTo(CUIVRE_EN_PLUS + " cuivre"), "le compteur ne dit pas la bourse après l'achat");
        }

        // Rouge d'abord : sans assez de cuivre (le prix moins un), le bouton ne fait rien : ni la bourse, ni l'équipement, ni
        // l'étal ne changent, et rien ne sonne.
        [Test]
        public void SansAssezDeCuivreLeBoutonNeChangeRien()
        {
            AllerALaHalte(false);
            string emplacement = marchand.Emplacements[0];
            var objet = Etal.AVendre(emplacement);
            int prix = PrixDuFichier(objet.Rarete);
            DonnerLaBourse(prix - 1);
            var porteAvant = equipement.Equipement.Portes.ToList();
            var montre = marchand.Emplacements.Select(marchand.ObjetDe).ToList();
            int notes = seuil.NotesJouees;
            int intensite = combo.Intensite.Valeur;
            var changements = Plan.Changements.ToList();

            AllerA(emplacement);
            Assert.That(marchand.Echanger(), Is.False, "l'achat a lieu sans assez de cuivre");
            Assert.That(run.Cuivre, Is.EqualTo(prix - 1), "un achat refusé change la bourse");
            Assert.That(equipement.Equipement.Portes, Is.EqualTo(porteAvant), "un achat refusé change l'équipement");
            Assert.That(marchand.Emplacements.Select(marchand.ObjetDe), Is.EqualTo(montre), "un achat refusé change l'étal");
            Assert.That(Etal.AVendre(emplacement), Is.SameAs(objet), "un achat refusé retire l'objet de l'étal du cœur");
            Assert.That(marchand.Achete(emplacement), Is.False);
            Assert.That(marchand.FormeVisible(emplacement), Is.True);
            Assert.That(seuil.NotesJouees, Is.EqualTo(notes), "un achat refusé fait sonner une note");
            Assert.That(combo.Intensite.Valeur, Is.EqualTo(intensite), "un achat refusé change l'intensité");
            Assert.That(Plan.Changements, Is.EqualTo(changements), "un achat refusé fait dater un changement de couches");
            Assert.That(marchand.Refus, Is.EqualTo(1));

            DonnerLaBourse(prix);
            Assert.That(marchand.Echanger(), Is.True, "au prix exact, l'achat n'a pas lieu : le refus ne prouve rien");
            Assert.That(run.Cuivre, Is.EqualTo(0));
        }

        // Rouge d'abord : le même bouton défait l'achat : la bourse retrouve le prix payé, l'ancien objet revient au héros (ou
        // l'emplacement se vide), et l'objet acheté redevient à vendre, au même prix ; on peut le racheter.
        [Test]
        public void LeMemeBoutonDefaitLAchatEtRendLePrixEtLAncienObjet()
        {
            AllerALaHalte(false);
            string emplacement = marchand.Emplacements[0];
            var objet = Etal.AVendre(emplacement);
            int prix = PrixDuFichier(objet.Rarete);
            int cuivre = prix + CUIVRE_EN_PLUS;
            DonnerLaBourse(cuivre);
            var ancien = equipement.Porte(emplacement);
            int intensite = combo.Intensite.Valeur;
            var changements = Plan.Changements.ToList();
            AllerA(emplacement);
            Assert.That(marchand.Echanger(), Is.True, "l'achat n'a pas lieu : le test ne prouve rien");
            int notes = seuil.NotesJouees;

            Assert.That(marchand.Echanger(), Is.True, "le même bouton ne défait pas l'achat");
            Assert.That(run.Cuivre, Is.EqualTo(cuivre), "défaire l'achat ne rend pas le prix payé");
            Assert.That(equipement.Porte(emplacement), Is.SameAs(ancien), "défaire l'achat ne rend pas l'ancien objet");
            Assert.That(marchand.Achete(emplacement), Is.False);
            Assert.That(marchand.ObjetDe(emplacement), Is.SameAs(objet), "l'objet rendu ne redevient pas à vendre");
            Assert.That(marchand.PrixDe(emplacement), Is.EqualTo(prix), "l'objet rendu n'est pas au même prix");
            Assert.That(marchand.FormeVisible(emplacement), Is.True);
            Assert.That(seuil.NotesJouees, Is.EqualTo(notes + 1), "défaire l'achat ne fait pas sonner de note");
            Assert.That(seuil.DerniereNote, Is.EqualTo((ancien ?? objet).Rarete), "la note n'est pas celle de l'objet rendu au héros, ou revenu sur l'étal");
            Assert.That(combo.Intensite.Valeur, Is.EqualTo(intensite), "la reprise change l'intensité");
            Assert.That(Plan.Changements, Is.EqualTo(changements), "la reprise fait dater un changement de couches");

            Assert.That(marchand.Echanger(), Is.True, "l'objet rendu ne se rachète pas");
            Assert.That(run.Cuivre, Is.EqualTo(CUIVRE_EN_PLUS));
            Assert.That(equipement.Porte(emplacement), Is.SameAs(objet));
        }

        // Le bouton d'équipement, par les vraies entrées : pressé devant l'objet, il l'achète, à cette image ; tenu, il ne
        // rend rien ; repressé, il rend l'achat.
        [Test]
        public void LeBoutonDEquipementAchetePuisRendEtTenuNeRefaitRien()
        {
            AllerALaHalte(false);
            controle.Entrees.Activer();
            string emplacement = marchand.Emplacements[0];
            var objet = Etal.AVendre(emplacement);
            int prix = PrixDuFichier(objet.Rarete);
            DonnerLaBourse(prix);
            var ancien = equipement.Porte(emplacement);
            AllerA(emplacement);

            Press(manette.buttonEast);
            Image(atteint + PAS);
            Assert.That(equipement.Porte(emplacement), Is.SameAs(objet), "le bouton d'équipement n'achète pas l'objet à portée");
            Assert.That(run.Cuivre, Is.EqualTo(0));
            for (int i = 0; i < 8; i++)
            {
                InputSystem.Update();
                Image(atteint + PAS);
            }
            Assert.That(marchand.Echanges, Is.EqualTo(1), "le bouton tenu achète ou rend encore");
            Release(manette.buttonEast);
            Image(atteint + PAS);

            Press(manette.buttonEast);
            Image(atteint + PAS);
            Release(manette.buttonEast);
            Assert.That(marchand.Echanges, Is.EqualTo(2), "le bouton repressé ne rend pas l'achat");
            Assert.That(equipement.Porte(emplacement), Is.SameAs(ancien));
            Assert.That(run.Cuivre, Is.EqualTo(prix));
        }

        // Rouge d'abord : la porte de la halte passée, l'étal se retire, l'achat reste au héros, et rien ne le reprend plus :
        // ni le marchand, ni la run. Le récit de la halte garde l'achat, à son prix.
        [Test]
        public void LaPortePasseePlusAucuneReprise()
        {
            AllerALaHalte(false);
            string emplacement = marchand.Emplacements[0];
            var objet = Etal.AVendre(emplacement);
            int prix = PrixDuFichier(objet.Rarete);
            DonnerLaBourse(prix + CUIVRE_EN_PLUS);
            AllerA(emplacement);
            Assert.That(marchand.Echanger(), Is.True, "l'achat n'a pas lieu : le test ne prouve rien");
            var positionDeLaPlace = marchand.PositionDe(emplacement);

            Franchir(0);
            Assert.That(run.EnHalte, Is.False);
            Assert.That(marchand.Pose, Is.False, "l'étal reste après la porte");
            Assert.That(marchand.PlateauVisible, Is.False, "le plateau reste après la porte");
            Assert.That(marchand.Emplacements, Is.Empty);
            Assert.That(marchand.FormeVisible(emplacement), Is.False);
            controle.Placer(positionDeLaPlace + Vector3.up);
            Physics.SyncTransforms();
            Assert.That(marchand.Echanger(), Is.False, "un achat se reprend après la porte");
            Assert.That(run.EchangerALEtal(emplacement), Is.False, "la run reprend un achat après la porte");
            Assert.That(equipement.Porte(emplacement), Is.SameAs(objet), "la porte fait perdre l'objet acheté");
            Assert.That(run.Cuivre, Is.EqualTo(CUIVRE_EN_PLUS), "la porte change la bourse");

            var halte = run.Run.Recit.Haltes.Single();
            var operation = halte.Operations.Single();
            Assert.That(operation.Nature, Is.EqualTo(NatureDOperation.Achat));
            Assert.That(operation.Objet, Is.SameAs(objet));
            Assert.That(operation.Prix, Is.EqualTo(prix), "le récit de la halte ne garde pas le prix du fichier");
        }

        // La carte du butin, posée sur le seuil et le marchand de la scène d'essai.
        CarteDuButin PoserLaCarte()
        {
            var carte = Poser(new GameObject("Carte d'essai")).AddComponent<CarteDuButin>();
            carte.seuil = seuil;
            carte.reglages = reglagesDuButin;
            carte.marchand = marchand;
            carte.NomDeLaTouche = touche => touche.ToUpperInvariant();
            return carte;
        }

        // Rouge d'abord : à la halte, la carte est cachée à la place de départ ; devant une place de l'étal elle dit le nom et
        // la rareté de l'objet, puis son prix lu dans le fichier ; après l'achat elle dit l'ancien objet (ou rien), puis ce
        // que la reprise rend. Entrées coupées, hors de portée et après la porte, elle est cachée.
        [Test]
        public void LaCarteDitLePrixDuFichierDevantLEtalEtCeQueRendLaReprise()
        {
            AllerALaHalte(false);
            var carte = PoserLaCarte();
            controle.Placer(run.PlaceDeDepart);
            Physics.SyncTransforms();
            carte.Actualiser();
            Assert.That(carte.Visible, Is.False, "la carte se voit à la place de départ, loin de l'étal");

            string emplacement = marchand.Emplacements[0];
            var objet = Etal.AVendre(emplacement);
            int prix = PrixDuFichier(objet.Rarete);
            Assert.That(prix, Is.EqualTo(run.Plan.Prix(objet.Rarete)), "le prix du fichier n'est pas celui du plan de la run");
            Assert.That(prix, Is.GreaterThan(0), "le prix est nul : le test ne prouve rien");
            var ancien = equipement.Porte(emplacement);
            DonnerLaBourse(prix + CUIVRE_EN_PLUS);

            AllerA(emplacement);
            carte.Actualiser();
            Assert.That(carte.Visible, Is.True, "la carte ne se voit pas devant une place de l'étal");
            Assert.That(carte.DevantLEtal, Is.True, "la carte ne dit pas qu'elle décrit une place de l'étal");
            var lignes = carte.Texte.Split('\n');
            Assert.That(lignes[0], Is.EqualTo(TextesDuButin.NomEtRarete(objet, run.EstNouveau(objet))),
                "la première ligne n'est pas le nom et la rareté de l'objet à vendre, marqué « nouveau » s'il n'avait jamais été vu");
            Assert.That(lignes[1], Is.EqualTo(prix + " cuivre"), "la deuxième ligne n'est pas le prix du fichier");
            Assert.That(lignes, Has.Length.LessThanOrEqualTo(7));

            Assert.That(marchand.Echanger(), Is.True, "l'achat n'a pas lieu : le test ne prouve rien");
            carte.Actualiser();
            Assert.That(carte.Visible, Is.True, "la carte se cache après l'achat");
            lignes = carte.Texte.Split('\n');
            Assert.That(lignes[0], Is.EqualTo(ancien != null ? TextesDuButin.NomEtRarete(ancien) : TextesDuButin.RIEN), "la première ligne n'est pas l'ancien objet laissé, ou rien");
            Assert.That(lignes[1], Is.EqualTo("rend " + prix + " cuivre"), "la deuxième ligne n'est pas ce que la reprise rend");
            Assert.That(lignes, Has.Length.LessThanOrEqualTo(7));

            controle.CouperLesEntrees(true);
            carte.Actualiser();
            Assert.That(carte.Visible, Is.False, "la carte se voit les entrées coupées");
            controle.CouperLesEntrees(false);
            carte.Actualiser();
            Assert.That(carte.Visible, Is.True, "la carte ne revient pas quand les entrées sont rendues");

            controle.Placer(run.PlaceDeDepart);
            Physics.SyncTransforms();
            carte.Actualiser();
            Assert.That(carte.Visible, Is.False, "la carte se voit hors de portée de l'étal");

            AllerA(emplacement);
            carte.Actualiser();
            Assert.That(carte.Visible, Is.True, "la carte ne se voit pas devant l'étal avant la porte : la preuve suivante ne prouve rien");
            Franchir(0);
            carte.Actualiser();
            Assert.That(carte.Visible, Is.False, "la carte se voit après la porte de la halte");
            Assert.That(carte.DevantLEtal, Is.False);
        }

        // Rouge d'abord : à intensité nulle et en milieu de mesure, l'achat ne fait dater aucun changement de couches, ni à
        // la mesure qui suit ni sur les suivantes : l'objet acheté ne fait rien entendre, et le morceau ne veut que sa
        // première couche.
        [Test]
        public void LAchatAIntensiteNulleNeFaitDaterAucunChangementDeCouches()
        {
            AllerALaHalte(false);
            string emplacement = marchand.Emplacements[0];
            var objet = Etal.AVendre(emplacement);
            DonnerLaBourse(PrixDuFichier(objet.Rarete));
            AllerA(emplacement);
            // Assez loin pour que l'intensité du combat d'avant soit retombée : le délai de la retombée, puis le temps de vider
            // l'intensité la plus haute, en mesures, et deux mesures de marge.
            int tempsDeRetombee = couches.tempsAvantLaRetombee + (int)Math.Ceiling(couches.intensiteMaximale / (double)couches.retombeeParTemps);
            long mesure = (long)Math.Ceiling(atteint / couches.tempsParMesure) + 2 + (long)Math.Ceiling(tempsDeRetombee / (double)couches.tempsParMesure);
            double instant = (mesure + MILIEU_DE_MESURE) * couches.tempsParMesure;
            Jouer(atteint + PAS, instant - PAS);
            Image(instant);
            Assert.That(run.EnHalte, Is.True);
            Assert.That(combo.Intensite.Valeur, Is.EqualTo(0), "l'intensité n'est pas retombée : le test ne prouve rien");
            Assert.That(Plan.CouchesVoulues, Is.EqualTo(1), "le morceau veut plus que sa première couche avant l'achat : le test ne prouve rien");
            var changements = Plan.Changements.ToList();

            Assert.That(marchand.Echanger(), Is.True, "l'achat n'a pas lieu : le test ne prouve rien");
            Assert.That(equipement.Porte(emplacement), Is.SameAs(objet), "l'objet acheté n'est pas équipé : le test ne prouve rien");
            Assert.That(Plan.Changements, Is.EqualTo(changements), "l'achat fait dater un changement de couches à l'instant de l'achat");
            const int MESURES_JOUEES = 3;
            Jouer(instant + PAS, instant + MESURES_JOUEES * couches.tempsParMesure);
            Assert.That(run.EnHalte, Is.True);
            Assert.That(Plan.Changements, Is.EqualTo(changements), "l'achat fait dater un changement de couches sur les mesures qui suivent");
            Assert.That(Plan.CouchesVoulues, Is.EqualTo(1), "l'achat fait vouloir plus que la première couche");
            Assert.That(combo.Intensite.Valeur, Is.EqualTo(0), "l'achat monte l'intensité");
        }
    }
}
