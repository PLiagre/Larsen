using System;
using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEngine;

namespace Larsen.Tests
{
    // Le répertoire en scène, sur la scène de la run montée loin de l'arène, avec le fichier de run du jeu et ses objets.
    // Un fichier du joueur qui ne connaît que la hache du grand ampli rend la première halte sûre : la première salle donne
    // la hache, les portes ne promettent plus que du cuivre, et l'étal, qui tire dans tout le butin sans les objets portés,
    // ne dresse que des objets jamais vus.
    //   - À la halte, la carte d'un objet jamais vu dit « nouveau » au bout de sa première ligne, teint de la couleur de la
    //     marque, sans ligne de plus ; l'objet rejoint le répertoire à l'image où l'étal est dressé. L'ancien objet laissé
    //     sur l'étal par un achat ne le dit pas.
    //   - À la run suivante, un objet vu à la halte d'avant ne dit plus « nouveau » ; un objet jamais vu le dit encore.
    //   - Sur cinquante runs du cœur en suite, partie chacune du répertoire que la précédente laisse, aucun seuil ne pose un
    //     objet hors du répertoire du départ de sa run ; un échantillon sans objet posé échoue, et un seuil jugé contre le
    //     seul départ du butin est vu dès qu'il pose un objet rencontré.
    public class RepertoireEnSceneTests : RunEnSceneEnEssai
    {
        const string SEULE_LA_HACHE = "connu hache-du-grand-ampli\n";
        const string HACHE = "hache-du-grand-ampli";
        const int RUNS = 50;
        // Les entrées dans le cercle essayées, un temps après l'autre, pour trouver une graine dont l'étal remontre un objet vu.
        const int ESSAIS_DE_GRAINE = 400;

        CarteDuButin PoserLaCarte()
        {
            var carte = Poser(new GameObject("Carte d'essai")).AddComponent<CarteDuButin>();
            carte.seuil = seuil;
            carte.reglages = reglagesDuButin;
            carte.marchand = marchand;
            carte.NomDeLaTouche = touche => touche.ToUpperInvariant();
            return carte;
        }

        string MarqueTeinte => "<color=#" + ColorUtility.ToHtmlStringRGBA(reglagesDuButin.couleurDeLaMarqueNouveau) + ">" + TextesDuButin.NOUVEAU + "</color>";

        // La carte devant la place de `emplacement` : sa première ligne dit l'objet de la place, marqué « nouveau » si et
        // seulement si `nouveau`, en sept lignes au plus, et le mot n'est sur aucune autre ligne.
        void LaCarteDit(CarteDuButin carte, string emplacement, bool nouveau, string ou)
        {
            AllerA(emplacement);
            carte.Actualiser();
            Assert.That(carte.DevantLEtal, Is.True, "la carte ne décrit pas la place de l'étal, " + ou);
            var objet = marchand.ObjetDe(emplacement);
            var lignes = carte.Texte.Split('\n');
            Assert.That(lignes, Has.Length.LessThanOrEqualTo(7), "la carte a plus de sept lignes, " + ou);
            string premiere = objet != null ? TextesDuButin.NomEtRarete(objet) + (nouveau ? TextesDuButin.MARQUE_NOUVEAU : "") : TextesDuButin.RIEN;
            Assert.That(lignes[0], Is.EqualTo(premiere), "la première ligne de la carte n'est pas celle attendue, " + ou);
            Assert.That(lignes.Skip(1).Any(l => l.Contains(TextesDuButin.NOUVEAU)), Is.False, "« nouveau » est écrit hors de la première ligne, " + ou);
            Assert.That(carte.MarqueNouveau, Is.EqualTo(nouveau), "la carte ne dit pas si l'objet est nouveau, " + ou);
            if (nouveau) Assert.That(carte.Affichage.text, Does.Contain(MarqueTeinte), "« nouveau » n'a pas la couleur de la marque, " + ou);
            else Assert.That(carte.Affichage.text, Does.Not.Contain("<color"), "la carte d'un objet connu porte une marque teinte, " + ou);
        }

        // Rouge d'abord : partie d'un répertoire qui ne connaît que la hache, la run arrive à sa première halte avec la hache
        // pour seul objet ; chaque place de l'étal montre un objet jamais vu, que la carte dit « nouveau », et qui est déjà
        // dans le répertoire. Acheté, l'objet laisse la hache sur l'étal, que la carte ne dit pas nouvelle.
        [Test]
        public void ALaHalteLaCarteDUnObjetJamaisVuDitNouveauEtIlRejointLeRepertoire()
        {
            UtiliserUnFichierDuJoueur(SEULE_LA_HACHE);
            Assert.That(run.Repertoire.Select(o => o.Nom), Is.EqualTo(new[] { HACHE }), "le fichier du joueur n'est pas lu");
            AllerJusquALaPorteDeLaHalte();
            Assert.That(equipement.Equipement.Portes.Select(o => o.Nom), Is.EqualTo(new[] { HACHE }), "le héros n'arrive pas à la halte avec la hache pour seul objet");
            Assert.That(run.Repertoire.Select(o => o.Nom), Is.EqualTo(new[] { HACHE }), "le répertoire grandit avant la halte");
            EntrerDansLaHalte();
            Image(atteint + PAS);

            var carte = PoserLaCarte();
            Assert.That(marchand.Emplacements, Is.EqualTo(Butin.Emplacements), "l'étal n'a pas une place par emplacement : le test ne prouve rien");
            foreach (string emplacement in marchand.Emplacements)
            {
                var objet = marchand.ObjetDe(emplacement);
                string ou = "devant « " + objet.Nom + " »";
                Assert.That(objet.Nom, Is.Not.EqualTo(HACHE), "l'étal dresse l'objet porté");
                Assert.That(run.Run.EtatDeDepart.Connait(objet), Is.False, "l'étal dresse un objet déjà connu : le test ne prouve rien");
                Assert.That(run.EstNouveau(objet), Is.True, "un objet jamais vu n'est pas nouveau, " + ou);
                Assert.That(marchand.EstNouveau(emplacement), Is.True, ou);
                Assert.That(run.Repertoire, Has.Member(objet), "l'objet dressé ne rejoint pas le répertoire à l'image où l'étal est dressé, " + ou);
                LaCarteDit(carte, emplacement, true, ou);
            }

            string arme = Butin.Emplacements[0];
            var hache = Butin.Trouver(HACHE);
            int prix = marchand.PrixDe(arme);
            if (run.Cuivre < prix) run.Run.Bourse.Ajouter(prix - run.Cuivre);
            AllerA(arme);
            Assert.That(marchand.Echanger(), Is.True, "l'achat n'a pas lieu : le test ne prouve rien");
            Assert.That(marchand.ObjetDe(arme), Is.SameAs(hache), "l'achat ne laisse pas la hache sur l'étal");
            Assert.That(marchand.EstNouveau(arme), Is.False, "la hache laissée sur l'étal est dite nouvelle");
            LaCarteDit(carte, arme, false, "devant la hache laissée");
        }

        // L'étal de la première halte d'une run du cœur partie de `etat` sur `graine`, jouée comme la joue
        // `AllerJusquALaPorteDeLaHalte` : chaque objet posé équipé, la porte prise tour à tour vers le cuivre ou un objet.
        IReadOnlyList<Objet> EtalDeLaPremiereHalte(ulong graine, EtatDuJoueur etat)
        {
            var reference = new Run(run.Plan, Butin, graine, etat);
            int choix = 0;
            for (int salles = 0; salles <= run.Plan.Series[0].SallesJouees; salles++)
            {
                reference.Nettoyer();
                if (reference.AuSeuil != null) reference.EchangerSurLeSeuil();
                if (reference.Portes[0].Destination == DestinationDePorte.Halte)
                {
                    reference.Prendre(0);
                    return Butin.Emplacements.Select(e => reference.Etal.AVendre(e)).Where(o => o != null).ToList();
                }
                reference.Prendre(Choisir(reference.Portes, choix++));
            }
            Assert.Fail("la run du cœur n'arrive pas à la halte");
            return null;
        }

        // Rouge d'abord : la première run rencontre à sa halte des objets jamais vus, puis le héros tombe. La run suivante, sur
        // une graine dont l'étal remontre l'un d'eux, arrive à sa halte : cet objet ne dit plus « nouveau », et chaque place
        // le dit si et seulement si son objet n'était pas connu au départ de la run.
        [Test]
        public void UnObjetVuALaRunDAvantNeDitPlusNouveau()
        {
            UtiliserUnFichierDuJoueur(SEULE_LA_HACHE);
            AllerJusquALaPorteDeLaHalte();
            EntrerDansLaHalte();
            Image(atteint + PAS);
            var vus = run.Run.Rencontres.ToList();
            Assert.That(vus, Is.Not.Empty, "la première halte ne fait rien rencontrer : le test ne prouve rien");
            Assert.That(vus.All(run.EstNouveau), Is.True, "les objets rencontrés à la première halte ne sont pas nouveaux");

            Franchir(0);
            Assert.That(run.Run.Etat, Is.EqualTo(EtatDeRun.EnSalle), "la porte de la halte ne mène pas à une salle");
            controle.Recevoir(controle.PointsDeVie);
            Image(atteint + PAS);
            relance.Relancer();
            Image(atteint + PAS);
            var etat = run.EtatDuJoueurLu;
            Assert.That(vus.All(etat.Connait), Is.True, "les objets rencontrés ne sont pas dans le répertoire de la run suivante");

            // Le héros attend hors du cercle ; à chaque temps, la graine qu'une entrée donnerait est jouée par le cœur.
            double t = Math.Floor(atteint) + 1;
            ulong graine = 0;
            for (int essai = 0; ; essai++)
            {
                Assert.That(essai, Is.LessThan(ESSAIS_DE_GRAINE), "aucune graine essayée ne remontre à l'étal un objet de la run d'avant");
                Image(t + 0.5);
                Assert.That(run.Partie, Is.False, "la run part sans que le héros entre dans le cercle");
                graine = (ulong)horloge.EchantillonsDeTousLesMorceaux;
                if (EtalDeLaPremiereHalte(graine, etat).Any(o => vus.Contains(o))) break;
                t += 1;
            }
            EntrerDansLeCercle(t);
            Assert.That(run.Run.Graine, Is.EqualTo(graine), "la run ne part pas sur la graine que l'essai a jouée");

            int choix = 0;
            for (int salles = 0; salles <= run.Plan.Series[0].SallesJouees; salles++)
            {
                Nettoyer();
                if (seuil.AuSol != null) EquiperAuSeuil();
                if (run.Run.Portes[0].Destination == DestinationDePorte.Halte) break;
                Franchir(Choisir(run.Run.Portes, choix++));
            }
            EntrerDansLaHalte();
            Image(atteint + PAS);

            var carte = PoserLaCarte();
            int revus = 0;
            foreach (string emplacement in marchand.Emplacements)
            {
                var objet = marchand.ObjetDe(emplacement);
                bool connu = etat.Connait(objet);
                string ou = "à la seconde run, devant « " + objet.Nom + " »";
                Assert.That(marchand.EstNouveau(emplacement), Is.EqualTo(!connu), ou);
                LaCarteDit(carte, emplacement, !connu, ou);
                if (vus.Contains(objet)) revus++;
            }
            Assert.That(revus, Is.GreaterThan(0), "l'étal de la seconde run ne remontre aucun objet de la run d'avant : le test ne prouve rien");
        }

        // Les fautes d'une suite de récits : un seuil qui pose un objet hors du répertoire que `repertoire` donne pour sa run,
        // et un échantillon où aucun seuil n'a posé d'objet. Rend aussi les objets posés.
        static List<string> FautesHorsDuRepertoire(IEnumerable<RecitDeRun> recits, Func<RecitDeRun, IReadOnlyList<Objet>> repertoire, out int poses)
        {
            var fautes = new List<string>();
            poses = 0;
            foreach (var recit in recits)
            {
                var connus = repertoire(recit);
                foreach (var salle in recit.Salles)
                {
                    if (salle.Donne == null) continue;
                    poses++;
                    if (!connus.Contains(salle.Donne)) fautes.Add("graine " + recit.Graine + ", " + salle.Nom + " : le seuil pose « " + salle.Donne.Nom + " », hors du répertoire du départ de sa run");
                }
            }
            if (poses == 0) fautes.Add("aucun objet posé : l'échantillon ne prouve rien");
            return fautes;
        }

        // Rouge d'abord : cinquante runs du cœur en suite sur les fichiers du jeu, chacune partie de l'état que la précédente
        // laisse : aucun seuil ne pose un objet hors du répertoire du départ de sa run, et des seuils posent des objets que
        // seul un étal d'une run d'avant a fait rencontrer. Un échantillon vide échoue, et le même contrôle, jugé contre le
        // seul départ du butin, voit ces objets rencontrés.
        [Test]
        public void SurCinquanteRunsAucunSeuilNePoseUnObjetHorsDuRepertoireDuDepartDeSaRun()
        {
            var plan = run.Plan;
            Assert.That(plan, Is.Not.Null, "le fichier de run du jeu est refusé : " + run.Refus);
            var suite = SuiteDeRuns.Jouer(plan, Butin, 1, RUNS, SuiteDeRuns.ChuteParDefaut);
            var recits = suite.Runs.Select(r => r.Recit).ToList();
            Assert.That(recits, Has.Count.EqualTo(RUNS));
            Assert.That(recits.All(r => r.Repertoire != null), Is.True, "un récit ne dit pas le répertoire de son départ");
            Assert.That(recits[0].Repertoire, Is.EqualTo(Butin.Depart), "la première run ne part pas du départ du butin");

            var fautes = FautesHorsDuRepertoire(recits, r => r.Repertoire, out int poses);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
            Assert.That(poses, Is.GreaterThan(RUNS), "peu d'objets posés : l'échantillon ne prouve rien");
            int rencontresPosees = recits.SelectMany(r => r.Salles).Count(s => s.Donne != null && !Butin.Depart.Contains(s.Donne));
            Assert.That(rencontresPosees, Is.GreaterThan(0), "aucun seuil ne pose un objet rencontré à une run d'avant : le répertoire ne grandit pas");

            Assert.That(FautesHorsDuRepertoire(new RecitDeRun[0], r => r.Repertoire, out _), Has.Some.Contain("aucun objet posé"), "un échantillon vide passe le contrôle");
            Assert.That(FautesHorsDuRepertoire(recits, r => Butin.Depart, out _), Is.Not.Empty, "un seuil qui pose un objet hors du départ n'est pas vu");
        }
    }
}
