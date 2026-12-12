using System;
using System.Collections;
using Larsen.Coeur;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // Le passage d'une porte (groupe « passage » : `-larsenScenario passage`), trois photos dans l'ordre de leur nom ; ce que
    // l'une laisse dans la scène, la suivante le reprend. La scène, la run, la salle, la caméra, le voile et la jauge de vie
    // sont ceux du jeu : rien n'est fabriqué à la main, et le passage n'est pas débranché : il se joue sur l'horloge audio
    // figée, un quart de temps du morceau par image (`PassageDesCaptures`). Le temps du jeu est arrêté ; personne ne marche et
    // aucun coup ne frappe. Le héros nettoie la première salle comme au groupe « run » (chaque ennemi qui entre tombe d'un coup),
    // puis franchit la première porte, posé au-delà d'elle. La caméra suit le héros à l'écart où la scène la tient.
    //   - « a-porte » : le héros entre dans le cercle, la run part, sa première salle est nettoyée, puis il franchit la
    //     première porte ouverte, et l'horloge avance d'un quart de temps : le voile commence à tomber, la salle est encore
    //     celle d'avant. Elle échoue si le passage ne part pas (`EnPassage` faux), si le voile n'est pas à une opacité
    //     strictement entre 0 et 1 ou si sa toile n'est pas allumée, ou si la salle a déjà changé.
    //   - « b-plus-noir » : l'horloge avance jusqu'au plus noir et s'y arrête ; figée, elle y reste pour la photo. La porte est
    //     prise : la salle est la suivante, chargée et en combat, le voile est à l'opacité 1 et sa toile allumée, et les jauges
    //     restent visibles sur le noir. Elle échoue si l'opacité n'est pas 1, si la salle n'est pas la suivante de la run (le
    //     fichier de la salle porte le nom que la run donne, différent de celui d'avant), si la toile du voile est éteinte, si la
    //     toile de la jauge de vie est éteinte ou si son ordre n'est pas strictement au-dessus de celui du voile.
    //   - « c-arrivee » : l'horloge avance jusqu'au voile levé : le passage est fini, le héros est à la place de départ de la
    //     run, dans la salle suivante en combat, et le voile est levé, sa toile éteinte. Elle échoue si le passage dure encore
    //     (`EnPassage` vrai), si l'opacité n'est pas 0, si le héros n'est pas à sa place de départ, si la salle n'est pas en
    //     combat, si la salle n'est plus la suivante de la run ou si la toile du voile est encore allumée.
    static class ScenarioPassage
    {
        // La première porte de la salle : elle mène à une salle, la première série n'ayant pas encore sa halte.
        const int PORTE = 0;
        // L'écart toléré entre la place que la run donne au héros et celle qu'il relit.
        const float TOLERANCE_M = 1e-3f;

        // Le fichier de la salle que la porte quitte : celui que « b-plus-noir » et « c-arrivee » ne doivent plus retrouver.
        static string salleDAvant;

        [ScenarioDeCapture("passage", "a-porte")]
        static IEnumerator Porte(Camera camera)
        {
            foreach (var image in ScenarioRun.DemarrerLaRun(camera)) yield return null;
            var s = ScenarioRun.Retrouver();
            foreach (var image in ScenarioRun.NettoyerLaSalle()) yield return null;

            var run = s.run.Run;
            if (run.Etat != EtatDeRun.SurLeSeuil || run.Portes.Count <= PORTE || run.Portes[PORTE].Destination != DestinationDePorte.Salle)
                throw new InvalidOperationException("la première salle nettoyée ne propose pas de porte vers une salle : " + ScenarioRun.DirePortes(s));
            if (s.run.Voile == null) throw new InvalidOperationException("la run n'a pas de voile du passage");
            salleDAvant = run.Salle;
            if (s.salle.fichier == null || s.salle.fichier.name != salleDAvant) throw new InvalidOperationException("la salle joue « " + (s.salle.fichier != null ? s.salle.fichier.name : "aucun fichier") + " » au lieu de « " + salleDAvant + " », celle de la run");

            // Le héros franchit la première porte ouverte, que la caméra suit à son écart de jeu ; aucun passage n'est en cours avant.
            if (s.run.EnPassage) throw new InvalidOperationException("un passage est en cours avant que le héros franchisse la porte");
            ScenarioRun.PoserAuDelaDeLaPorte(s, PORTE);
            camera.transform.position = s.heros.transform.position + ScenarioRun.ecartDeJeu;
            yield return null;
            if (!s.run.EnPassage) throw new InvalidOperationException("le héros posé au-delà de la porte « " + MotsDesPortes.Mot(run.Portes[PORTE]) + " » ne lance aucun passage");

            // Un quart de temps : le voile commence à tomber.
            foreach (var image in PassageDesCaptures.UnQuartDeTemps(s.horloge, PoserLeTemps)) yield return null;
            s.run.Voile.Actualiser();
            for (int i = 0; i < ScenarioRun.IMAGES_DE_POSE; i++) yield return null;

            if (!s.run.EnPassage) throw new InvalidOperationException("le passage est fini après un quart de temps");
            float opacite = s.run.OpaciteDuVoile;
            if (!(opacite > 0f && opacite < 1f)) throw new InvalidOperationException("le voile est à l'opacité " + opacite + " après un quart de temps, au lieu d'une valeur strictement entre 0 et 1");
            if (s.run.PhaseDuPassage != PhaseDuPassage.Fermeture) throw new InvalidOperationException("le passage est en phase " + s.run.PhaseDuPassage + " au lieu de la fermeture");
            if (s.run.Run.Salle != salleDAvant || s.salle.fichier.name != salleDAvant) throw new InvalidOperationException("la salle a déjà changé : « " + s.salle.fichier.name + " » (la run dit « " + s.run.Run.Salle + " ») au lieu de « " + salleDAvant + " »");
            if (!s.run.Voile.Visible) throw new InvalidOperationException("la toile du voile n'est pas allumée alors que le voile tombe");
        }

        [ScenarioDeCapture("passage", "b-plus-noir")]
        static IEnumerator PlusNoir(Camera camera)
        {
            var s = ScenarioRun.Retrouver();
            if (ScenarioRun.source == null || salleDAvant == null || !s.run.EnPassage || s.run.PhaseDuPassage != PhaseDuPassage.Fermeture)
                throw new InvalidOperationException("« a-porte » n'a pas laissé le voile en train de tomber : « b-plus-noir » se joue après lui");

            // L'horloge avance jusqu'au plus noir et s'y arrête : figée, elle y reste pour la photo.
            foreach (var image in PassageDesCaptures.JusquAuPlusNoir(s.run, s.horloge, PoserLeTemps)) yield return null;
            camera.transform.position = s.heros.transform.position + ScenarioRun.ecartDeJeu;
            s.run.Voile.Actualiser();
            for (int i = 0; i < ScenarioRun.IMAGES_DE_POSE; i++) yield return null;

            float opacite = s.run.OpaciteDuVoile;
            if (opacite != 1f) throw new InvalidOperationException("le voile est à l'opacité " + opacite + " au plus noir, au lieu de 1");
            VerifierLaSalleSuivante(s, "au plus noir");
            if (!s.run.Voile.Visible) throw new InvalidOperationException("la toile du voile n'est pas allumée au plus noir");

            // Les jauges restent visibles sur le noir : leur toile est allumée et passe au-dessus de celle du voile.
            var jauge = Object.FindFirstObjectByType<JaugeDeVie>();
            if (jauge == null) throw new InvalidOperationException("la scène n'a pas de JaugeDeVie");
            var toile = jauge.Toile;
            if (toile == null || !toile.enabled || !toile.gameObject.activeInHierarchy) throw new InvalidOperationException("la toile de la jauge de vie n'est pas allumée au plus noir");
            if (toile.sortingOrder <= s.run.Voile.Toile.sortingOrder)
                throw new InvalidOperationException("la toile de la jauge de vie (ordre " + toile.sortingOrder + ") n'est pas au-dessus de celle du voile (ordre " + s.run.Voile.Toile.sortingOrder + ")");
        }

        [ScenarioDeCapture("passage", "c-arrivee")]
        static IEnumerator Arrivee(Camera camera)
        {
            var s = ScenarioRun.Retrouver();
            if (ScenarioRun.source == null || salleDAvant == null || !s.run.EnPassage || s.run.OpaciteDuVoile < 1f)
                throw new InvalidOperationException("« b-plus-noir » n'a pas laissé le voile au plus noir : « c-arrivee » se joue après lui");

            // L'horloge avance jusqu'au voile levé ; la caméra suit le héros à son écart de jeu.
            foreach (var image in PassageDesCaptures.JusquAuVoileLeve(s.run, s.horloge, PoserLeTemps)) yield return null;
            camera.transform.position = s.heros.transform.position + ScenarioRun.ecartDeJeu;
            s.run.Voile.Actualiser();
            for (int i = 0; i < ScenarioRun.IMAGES_DE_POSE; i++) yield return null;

            if (s.run.EnPassage) throw new InvalidOperationException("le passage dure encore : phase " + s.run.PhaseDuPassage + ", opacité " + s.run.OpaciteDuVoile);
            if (s.run.OpaciteDuVoile != 0f) throw new InvalidOperationException("le voile est à l'opacité " + s.run.OpaciteDuVoile + " le passage fini, au lieu de 0");
            float ecart = Vector3.Distance(s.heros.transform.position, s.run.PlaceDeDepart);
            if (ecart > TOLERANCE_M) throw new InvalidOperationException("le héros n'est pas à sa place de départ : " + s.heros.transform.position + " au lieu de " + s.run.PlaceDeDepart);
            if (Vector3.Distance(camera.transform.position - s.heros.transform.position, ScenarioRun.ecartDeJeu) > TOLERANCE_M)
                throw new InvalidOperationException("la caméra n'est pas à son écart de jeu du héros");
            VerifierLaSalleSuivante(s, "le voile levé");
            if (s.salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("la salle suivante n'est pas en combat : " + s.salle.Etat);
            if (s.run.Voile.Visible) throw new InvalidOperationException("la toile du voile est encore allumée le voile levé");
        }

        // La run est dans la salle qu'elle vient de prendre : une salle en combat que la salle charge sous le nom que la run lui
        // donne, et que « a-porte » ne voyait pas.
        static void VerifierLaSalleSuivante(ScenarioRun.Scene s, string quand)
        {
            var run = s.run.Run;
            if (run == null || run.Etat != EtatDeRun.EnSalle) throw new InvalidOperationException("la run n'est pas dans une salle " + quand + " : " + (run != null ? run.Etat.ToString() : "aucune run"));
            if (run.Salle == salleDAvant) throw new InvalidOperationException("la run est encore dans « " + salleDAvant + " » " + quand);
            if (s.salle.fichier == null || s.salle.fichier.name != run.Salle)
                throw new InvalidOperationException("la salle joue « " + (s.salle.fichier != null ? s.salle.fichier.name : "aucun fichier") + " » " + quand + " au lieu de « " + run.Salle + " », celle de la run");
        }

        static void PoserLeTemps(double temps) => ScenarioRun.source.TempsDsp = temps;
    }
}
