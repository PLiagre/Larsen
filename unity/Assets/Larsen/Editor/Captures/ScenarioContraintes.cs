using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using Larsen.Coeur;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // Les contraintes de la run (groupe « contraintes » : `-larsenScenario contraintes`), trois photos dans l'ordre de leur
    // nom ; ce que l'une laisse dans la scène, la suivante le reprend. La scène, la run, les pierres, la carte et la pause sont
    // celles du jeu : une contrainte se prend par `PierresDesContraintes.Basculer`, le chemin du bouton d'équipement.
    // Le fichier du joueur vit dans un dossier temporaire neuf, jamais celui de la machine : il compte une victoire et le
    // répertoire de départ du butin, et la dernière photo le supprime, comme tout échec.
    //   - « a-pierres-eteintes » : le héros à sa place de départ, les quatre pierres dressées derrière lui, toutes éteintes,
    //     la caméra à l'écart où elle suit le héros. Elle échoue si les pierres ne sont pas dressées, pas quatre, ou pas
    //     éteintes.
    //   - « b-pierre-allumee-carte » : le héros devant la deuxième pierre, « coups lourds », prise ; la pierre est allumée et la
    //     carte se voit, qui dit « coups lourds » et « butin : 1 sur 3 ».
    //   - « c-pause-contraintes » : le héros devant la troisième pierre, « halte seche », prise de même ; la pause ouverte dit
    //     « Contraintes : coups lourds, halte seche ».
    // L'horloge audio est figée sur une sortie muette et le temps du jeu arrêté : rien ne dépend de la cadence de la capture.
    // Personne ne marche et aucun coup ne frappe.
    static class ScenarioContraintes
    {
        const string ENNEMIS_ENDURCIS = "ennemis-endurcis";
        const string COUPS_LOURDS = "coups-lourds";
        const string HALTE_SECHE = "halte-seche";
        const string VAGUES_PRESSEES = "vagues-pressees";
        const int PIERRES = 4;
        const string BUTIN_ATTENDU = "butin : 1 sur 3";
        const string NOM_ATTENDU = "coups lourds";
        const string RANGEE_ATTENDUE = "Contraintes : coups lourds, halte seche";
        // Les couleurs lues sur un rendu passent par des flottants : elles se comparent au millième.
        const float TOLERANCE = 1e-3f;
        // La part du rayon de portée dont le héros se tient devant la pierre, côté cercle.
        const float PART_DU_RAYON = 0.5f;

        // Le dossier temporaire du fichier du joueur et son chemin.
        static string dossier;
        static string chemin;
        // L'écart de la caméra au héros à la scène, et la hauteur du héros : la caméra le suit, le héros garde son sol.
        static Vector3 ecartDeJeu;
        static float hauteurDuHeros;

        [ScenarioDeCapture("contraintes", "a-pierres-eteintes")]
        static IEnumerator PierresEteintes(Camera camera)
        {
            bool fini = false;
            try
            {
                ScenarioEnnemi.MettreLEnnemiDeCote();
                var s = ScenarioRun.Retrouver();
                var pierres = Retrouver<PierresDesContraintes>();
                if (pierres.run != s.run || pierres.heros != s.heros) throw new InvalidOperationException("les pierres ne suivent pas la run et le héros de la scène");
                if (!s.run.Preparer()) throw new InvalidOperationException("la run ne peut pas se jouer : " + s.run.Refus);
                if (s.run.Partie || s.salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la run est déjà partie : « a-pierres-eteintes » se joue depuis le départ de la scène");

                // Le fichier du joueur : une victoire et le répertoire de départ, rien de pris.
                dossier = Path.Combine(Path.GetTempPath(), "larsen-contraintes-" + Guid.NewGuid().ToString("N"));
                chemin = Path.Combine(dossier, FichierDuJoueur.NOM_DU_FICHIER);
                if (File.Exists(chemin)) throw new InvalidOperationException("le fichier du joueur existe déjà : " + chemin);
                var butin = s.run.equipement.Butin;
                if (butin == null) throw new InvalidOperationException("la run n'a pas de butin : " + s.run.equipement.Refus);
                Directory.CreateDirectory(dossier);
                File.WriteAllText(chemin, new EtatDuJoueur(butin, butin.Depart, new Objet[0], 1, new string[0]).Ecrire(), new UTF8Encoding(false));
                s.run.UtiliserLeFichierDuJoueur(chemin);
                if (!s.run.FichierDuJoueurLu || s.run.EtatDuJoueur == null || s.run.EtatDuJoueur.Victoires != 1)
                    throw new InvalidOperationException("le fichier du joueur n'est pas lu avec sa victoire : " + chemin);

                hauteurDuHeros = s.heros.transform.position.y;
                ecartDeJeu = camera.transform.position - s.heros.transform.position;

                Time.timeScale = 0f;
                ScenarioRun.source = new ScenarioRun.SourceAudioFigee { TempsDsp = 1 };
                s.horloge.FabriqueDesSorties = (rang, audio) => new ScenarioRun.SortieMuette();
                s.horloge.UtiliserLesPreferences(new PreferencesDuTemps(s.horloge.reglages, null));
                if (!s.horloge.Demarrer(ScenarioRun.source)) throw new InvalidOperationException("le morceau ne part pas");
                s.horloge.Taire();

                for (int i = 0; i < ScenarioRun.IMAGES_DE_POSE; i++) yield return null;
                pierres.Actualiser();

                if (Vector3.Distance(s.heros.transform.position, s.run.PlaceDeDepart) > 1e-3f)
                    throw new InvalidOperationException("le héros n'est pas à sa place de départ : " + s.heros.transform.position + " au lieu de " + s.run.PlaceDeDepart);
                if (!pierres.Dressees) throw new InvalidOperationException("les pierres ne sont pas dressées, un joueur à une victoire devant son cercle");
                if (pierres.Noms.Count != PIERRES) throw new InvalidOperationException("les pierres sont " + pierres.Noms.Count + " [" + string.Join(", ", pierres.Noms) + "] au lieu de " + PIERRES);
                if (!pierres.Noms.SequenceEqual(new[] { ENNEMIS_ENDURCIS, COUPS_LOURDS, HALTE_SECHE, VAGUES_PRESSEES }))
                    throw new InvalidOperationException("les pierres ne sont pas dans l'ordre du fichier de run : " + string.Join(", ", pierres.Noms));
                if (s.run.Contraintes.Count != 0) throw new InvalidOperationException("une contrainte est déjà prise : " + string.Join(", ", s.run.Contraintes.Select(c => c.Nom)));
                if (pierres.NomAPortee() != null) throw new InvalidOperationException("le héros à sa place de départ a déjà la pierre « " + pierres.NomAPortee() + " » à portée");
                var eteinte = (Vector4)pierres.reglages.couleurDUnePierreEteinte;
                var allumee = (Vector4)pierres.reglages.couleurDUnePierreAllumee;
                if (Vector4.Distance(eteinte, allumee) < TOLERANCE) throw new InvalidOperationException("la couleur d'une pierre éteinte est celle d'une pierre allumée : la photo ne prouve rien");
                foreach (var nom in pierres.Noms)
                {
                    if (!pierres.FormeVisible(nom)) throw new InvalidOperationException("la pierre « " + nom + " » ne se voit pas");
                    var lue = (Vector4)pierres.CouleurDe(nom);
                    if (Vector4.Distance(lue, eteinte) > TOLERANCE) throw new InvalidOperationException("la pierre « " + nom + " » n'est pas éteinte : " + lue);
                }
                fini = true;
            }
            finally
            {
                if (!fini) Nettoyer();
            }
        }

        [ScenarioDeCapture("contraintes", "b-pierre-allumee-carte")]
        static IEnumerator PierreAllumeeCarte(Camera camera)
        {
            bool fini = false;
            try
            {
                var s = ScenarioRun.Retrouver();
                var pierres = Retrouver<PierresDesContraintes>();
                var carte = Retrouver<CarteDuButin>();
                if (chemin == null || !pierres.Dressees || s.run.Partie) throw new InvalidOperationException("« a-pierres-eteintes » n'a pas laissé les pierres dressées : « b-pierre-allumee-carte » se joue après lui");
                if (carte.pierres != pierres) throw new InvalidOperationException("la carte du butin ne lit pas les pierres de la scène");

                foreach (var image in AllerALaPierre(camera, s, pierres, COUPS_LOURDS)) yield return null;
                if (!pierres.Basculer()) throw new InvalidOperationException("le bouton devant la pierre « " + COUPS_LOURDS + " » ne prend pas la contrainte");
                if (!s.run.EstPrise(COUPS_LOURDS)) throw new InvalidOperationException("la contrainte « " + COUPS_LOURDS + " » n'est pas prise");
                for (int i = 0; i < ScenarioRun.IMAGES_DE_POSE; i++) yield return null;
                carte.Actualiser();

                VerifierLesPierres(pierres, COUPS_LOURDS);
                if (!carte.DevantUnePierre) throw new InvalidOperationException("la carte ne décrit pas la pierre devant laquelle le héros se tient : « " + carte.Texte.Replace("\n", " / ") + " »");
                string texte = carte.Texte;
                if (!texte.Contains(NOM_ATTENDU)) throw new InvalidOperationException("la carte ne dit pas « " + NOM_ATTENDU + " » : « " + texte.Replace("\n", " / ") + " »");
                if (!texte.Contains(BUTIN_ATTENDU)) throw new InvalidOperationException("la carte ne dit pas « " + BUTIN_ATTENDU + " » : « " + texte.Replace("\n", " / ") + " »");
                fini = true;
            }
            finally
            {
                if (!fini) Nettoyer();
            }
        }

        [ScenarioDeCapture("contraintes", "c-pause-contraintes")]
        static IEnumerator PauseContraintes(Camera camera)
        {
            try
            {
                var s = ScenarioRun.Retrouver();
                var pierres = Retrouver<PierresDesContraintes>();
                var pause = Retrouver<EcranDuTemps>();
                if (chemin == null || !pierres.Dressees || s.run.Partie || !s.run.EstPrise(COUPS_LOURDS) || pause.Ouvert)
                    throw new InvalidOperationException("« b-pierre-allumee-carte » n'a pas laissé « " + COUPS_LOURDS + " » prise, la pause fermée : « c-pause-contraintes » se joue après lui");
                if (pause.run != s.run) throw new InvalidOperationException("la pause ne lit pas la run de la scène");

                foreach (var image in AllerALaPierre(camera, s, pierres, HALTE_SECHE)) yield return null;
                if (!pierres.Basculer()) throw new InvalidOperationException("le bouton devant la pierre « " + HALTE_SECHE + " » ne prend pas la contrainte");
                if (!s.run.EstPrise(HALTE_SECHE) || !s.run.EstPrise(COUPS_LOURDS) || s.run.Contraintes.Count != 2)
                    throw new InvalidOperationException("la run ne tient pas « " + COUPS_LOURDS + " » et « " + HALTE_SECHE + " » : " + string.Join(", ", s.run.Contraintes.Select(c => c.Nom)));
                VerifierLesPierres(pierres, COUPS_LOURDS, HALTE_SECHE);

                pause.Ouvrir();
                if (!pause.Ouvert) throw new InvalidOperationException("la pause ne s'ouvre pas");
                for (int i = 0; i < ScenarioRun.IMAGES_DE_POSE; i++) yield return null;

                if (pause.Toile == null || !pause.Toile.enabled || !pause.Toile.gameObject.activeInHierarchy) throw new InvalidOperationException("la toile de la pause n'est pas à l'écran");
                var rangee = pause.RangeeDesContraintes;
                if (rangee == null || !rangee.gameObject.activeInHierarchy) throw new InvalidOperationException("la pause ne montre pas la rangée des contraintes");
                if (rangee.text != RANGEE_ATTENDUE) throw new InvalidOperationException("la rangée des contraintes dit « " + rangee.text + " » au lieu de « " + RANGEE_ATTENDUE + " »");
            }
            finally
            {
                // Le fichier du joueur n'est pas celui de la machine : il ne survit pas à la dernière photo, ni à un échec.
                Nettoyer();
            }
        }

        // Pose le héros à `PART_DU_RAYON` du rayon de portée devant la pierre de la contrainte `nom`, côté cercle : la pierre
        // reste la plus proche, à portée, et le héros ne la cache pas sur la photo. La caméra suit à son écart de jeu ; des images
        // passent, puis la carte se refait. Échoue si cette pierre n'est pas la seule à portée, ou si la run est partie.
        static IEnumerable AllerALaPierre(Camera camera, ScenarioRun.Scene s, PierresDesContraintes pierres, string nom)
        {
            if (!pierres.Noms.Contains(nom)) throw new InvalidOperationException("il n'y a pas de pierre « " + nom + " » : " + string.Join(", ", pierres.Noms));
            var pierre = pierres.PositionDe(nom);
            var devant = s.run.PlaceDeDepart - pierre;
            devant.y = 0;
            if (!(devant.sqrMagnitude > 0)) throw new InvalidOperationException("la pierre « " + nom + " » est sur la place de départ : le côté du cercle n'a pas de direction");
            var place = pierre + devant.normalized * (pierres.seuil.reglages.rayonDuButin * PART_DU_RAYON);
            place.y = hauteurDuHeros;
            s.heros.Placer(place);
            Physics.SyncTransforms();
            camera.transform.position = place + ecartDeJeu;
            for (int i = 0; i < ScenarioRun.IMAGES_DE_POSE; i++) yield return null;
            Retrouver<CarteDuButin>().Actualiser();
            if (s.run.Partie) throw new InvalidOperationException("le héros devant la pierre « " + nom + " » fait partir la run");
            if (pierres.NomAPortee() != nom) throw new InvalidOperationException("le héros posé devant la pierre « " + nom + " » a « " + pierres.NomAPortee() + " » à portée");
        }

        // Les quatre pierres se voient, allumées si leur nom est dans `prises`, éteintes sinon.
        static void VerifierLesPierres(PierresDesContraintes pierres, params string[] prises)
        {
            if (!pierres.Dressees || pierres.Noms.Count != PIERRES) throw new InvalidOperationException("les pierres ne sont plus quatre et dressées");
            foreach (var nom in pierres.Noms)
            {
                if (!pierres.FormeVisible(nom)) throw new InvalidOperationException("la pierre « " + nom + " » ne se voit pas");
                bool allumee = prises.Contains(nom);
                var attendue = (Vector4)(allumee ? pierres.reglages.couleurDUnePierreAllumee : pierres.reglages.couleurDUnePierreEteinte);
                var lue = (Vector4)pierres.CouleurDe(nom);
                if (Vector4.Distance(lue, attendue) > TOLERANCE) throw new InvalidOperationException("la pierre « " + nom + " » devrait être " + (allumee ? "allumée" : "éteinte") + ", elle est " + lue);
            }
        }

        // Supprime le dossier du fichier du joueur, s'il a été fait.
        static void Nettoyer()
        {
            if (dossier != null && Directory.Exists(dossier)) Directory.Delete(dossier, true);
        }

        static T Retrouver<T>() where T : Object
        {
            var trouve = Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
