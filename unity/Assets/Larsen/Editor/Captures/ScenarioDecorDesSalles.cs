using System;
using System.Collections;
using System.IO;
using System.Linq;
using Larsen.Coeur;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // Le décor des salles (groupe « decor-des-salles » : `-larsenScenario decor-des-salles`), cinq photos dans l'ordre de leur
    // nom ; ce que l'une laisse dans la scène, la suivante le reprend. Chaque photo montre, de trois quarts, la moitié
    // nord-est du sol et le décor posé au-delà, le héros et un ennemi de contact à mi-annonce, sa zone à moitié remplie.
    //   - « a-depart » : la run n'est pas partie, c'est le décor de la salle du départ (`salleDuDepart`), la première de la
    //     run.
    //   - « b-serie-1 », « c-serie-2 », « d-serie-3 » : la run part du cercle, puis la salle charge (`Charger`) un fichier de
    //     chaque série ; le héros se tient hors du cercle, la salle attend et aucune vague n'entre. La première, celle du
    //     départ, garde le décor de « a-depart ».
    //   - « e-halte » : la relance clôt la run, qui repart du cercle et est menée jusqu'à sa halte, salles nettoyées et
    //     portes prises.
    // Chaque photo échoue si le décor posé n'est pas celui que la donnée donne à ce lieu (la salle en cours, ses places,
    // dans l'ordre), si aucun feu n'est dans l'image, si l'ennemi n'est pas à mi-annonce, ou si un décor passe entre la
    // caméra et l'ennemi, sa zone ou le héros. L'horloge audio est figée sur une sortie muette et le temps du jeu arrêté :
    // le scénario pose l'instant du morceau à la main, et l'annonce, qui ne lit que cette horloge, reste à moitié. La run
    // enregistre l'état du joueur dans un fichier temporaire, jamais dans celui du jeu.
    static class ScenarioDecorDesSalles
    {
        const int IMAGES_DE_POSE = 6;
        // La vue : la rotation de trois quarts de la scène, à cette distance de la cible, un point du quart nord-est du sol,
        // pour montrer le sol, le héros et le décor au-delà des bords du fond.
        const float INCLINAISON = 50f;
        const float CAP = 45f;
        const float DISTANCE_M = 38f;
        const float PART_DE_LA_CIBLE = 0.6f;
        // Le héros se tient là, au nord-est du centre, hors du cercle de départ et de celui du boss.
        static readonly Vector2 PLACE_DU_HEROS = new Vector2(2f, 2f);
        // L'ennemi se pose au nord-est du héros, à cette part de sa portée de déclenchement : il annonce sans approcher.
        const float PART_DE_LA_PORTEE = 0.8f;
        // Le héros entre dans le cercle à cette part de temps après le temps en cours : au milieu d'un temps.
        const double PART_DE_L_ENTREE = 1.5;
        const float TOLERANCE_DE_L_ANNONCE = 0.01f;
        const int FEUX_AU_MOINS = 1;
        // Un fichier de chaque série, dont le décor met au moins un feu dans la vue.
        static readonly string[] SALLES = { "serie-1-salle-1", "serie-2-salle-2", "serie-3-salle-1" };

        static ControleDeLEnnemi annonce;
        static string dossierDuJoueur;

        [ScenarioDeCapture("decor-des-salles", "a-depart")]
        static IEnumerator Depart(Camera camera)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            var s = ScenarioAmbiance.Retrouver();
            var poseur = Retrouver<PoseurDuDecor>();
            if (!s.run.Preparer()) throw new InvalidOperationException("la run ne peut pas se jouer : " + s.run.Refus);
            if (!s.boss.Preparer()) throw new InvalidOperationException("le boss ne peut pas se jouer : " + s.boss.Refus);
            if (s.run.Partie || s.boss.Engage || s.salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la scène n'est pas au départ : « a-depart » se joue avant toute entrée");

            // La run lit et enregistre l'état du joueur dans un fichier neuf, hors du jeu.
            dossierDuJoueur = Path.Combine(Path.GetTempPath(), "larsen-decor-des-salles-" + Guid.NewGuid().ToString("N"));
            s.run.UtiliserLeFichierDuJoueur(Path.Combine(dossierDuJoueur, FichierDuJoueur.NOM_DU_FICHIER));
            ScenarioAmbiance.hauteurDuHeros = s.heros.transform.position.y;

            // Le morceau des salles repart sur une horloge audio figée, sans aucune source qui joue.
            Time.timeScale = 0f;
            ScenarioAmbiance.source = new ScenarioAmbiance.SourceAudioFigee { TempsDsp = 1 };
            s.horloge.FabriqueDesSorties = (rang, audio) => new ScenarioAmbiance.SortieMuette();
            s.horloge.UtiliserLesPreferences(new PreferencesDuTemps(s.horloge.reglages, null));
            if (!s.horloge.Demarrer(ScenarioAmbiance.source)) throw new InvalidOperationException("le morceau ne part pas");
            ScenarioAmbiance.source.TempsDsp = s.horloge.Depart + 2 * ScenarioAmbiance.DureeDUnTemps(s);
            yield return null;
            if (!s.horloge.Commence) throw new InvalidOperationException("le morceau n'a pas commencé");

            foreach (var image in Photographier(camera, s, poseur, poseur.decor.salleDuDepart)) yield return null;
        }

        [ScenarioDeCapture("decor-des-salles", "b-serie-1")]
        static IEnumerator SerieQuiPresente(Camera camera) => SalleDeLaRun(camera, SALLES[0]);

        [ScenarioDeCapture("decor-des-salles", "c-serie-2")]
        static IEnumerator SerieQuiMele(Camera camera) => SalleDeLaRun(camera, SALLES[1]);

        [ScenarioDeCapture("decor-des-salles", "d-serie-3")]
        static IEnumerator SerieQuiPresse(Camera camera) => SalleDeLaRun(camera, SALLES[2]);

        [ScenarioDeCapture("decor-des-salles", "e-halte")]
        static IEnumerator Halte(Camera camera)
        {
            var s = ScenarioAmbiance.Retrouver();
            var poseur = Retrouver<PoseurDuDecor>();
            if (ScenarioAmbiance.source == null) throw new InvalidOperationException("« a-depart » n'a pas figé l'horloge : « e-halte » se joue après lui");
            RetirerLAnnonce();
            yield return null;

            // La relance clôt la run ; elle repart du cercle, et sa première série est menée jusqu'à la halte.
            s.relance.Relancer();
            if (s.run.Partie) throw new InvalidOperationException("la relance ne clôt pas la run");
            foreach (var image in EntrerDansLeCercle(s)) yield return null;
            int sallesDeLaSerie = s.run.Plan.Series[0].SallesJouees;
            for (int salles = 1; ; salles++)
            {
                if (salles > sallesDeLaSerie) throw new InvalidOperationException("la première série ne mène pas à la halte après " + sallesDeLaSerie + " salle(s) : " + ScenarioAmbiance.DirePortes(s));
                foreach (var image in ScenarioAmbiance.NettoyerLaSalle(s)) yield return null;
                int porte = ScenarioAmbiance.IndiceDeLaPorte(s);
                bool versLaHalte = s.run.Run.Portes[porte].Destination == DestinationDePorte.Halte;
                foreach (var image in ScenarioAmbiance.PasserLaPorte(s, porte)) yield return null;
                if (versLaHalte) break;
            }
            if (!s.run.EnHalte || !s.salle.EnHalte) throw new InvalidOperationException("la porte de la dernière salle de la série ne mène pas à la halte : " + s.run.Run.Etat);

            foreach (var image in Photographier(camera, s, poseur, DecorDesSalles.HALTE)) yield return null;
            if (!s.run.EnHalte) throw new InvalidOperationException("la run a quitté la halte pendant la pose");
            try
            {
                if (Directory.Exists(dossierDuJoueur)) Directory.Delete(dossierDuJoueur, true);
            }
            catch (IOException)
            {
                // Un fichier encore ouvert reste dans le dossier temporaire : la photo ne dépend pas de lui.
            }
        }

        // La run partie du cercle (une fois), la salle charge le fichier `nom` de la run, le héros hors du cercle : elle
        // attend, sans vague, et le décor de ce fichier se pose.
        static IEnumerator SalleDeLaRun(Camera camera, string nom)
        {
            var s = ScenarioAmbiance.Retrouver();
            var poseur = Retrouver<PoseurDuDecor>();
            if (ScenarioAmbiance.source == null) throw new InvalidOperationException("« a-depart » n'a pas figé l'horloge : « " + nom + " » se joue après lui");
            RetirerLAnnonce();
            yield return null;

            if (!s.run.Partie)
                foreach (var image in EntrerDansLeCercle(s)) yield return null;
            var fichier = s.run.salles.FirstOrDefault(f => f != null && f.name == nom);
            if (fichier == null) throw new InvalidOperationException("la run n'a pas de fichier de salle « " + nom + " »");

            // Hors du cercle d'abord : la salle remise attend son cercle, et la run ne repart pas.
            PlacerLeHeros(s);
            if (!s.salle.Charger(fichier)) throw new InvalidOperationException("la salle refuse « " + nom + " » : " + s.salle.Refus);
            yield return null;
            if (!s.run.Partie) throw new InvalidOperationException("la run s'est arrêtée quand la salle a chargé « " + nom + " »");
            if (s.salle.fichier != fichier) throw new InvalidOperationException("la salle a chargé « " + (s.salle.fichier != null ? s.salle.fichier.name : "rien") + " » au lieu de « " + nom + " »");
            if (s.salle.Etat != EtatDeLaSalle.Attente || s.salle.EnnemisVivants != 0) throw new InvalidOperationException("la salle chargée n'attend pas, sans ennemi : " + s.salle.Etat);

            foreach (var image in Photographier(camera, s, poseur, nom)) yield return null;
        }

        // Le héros entre dans le cercle au milieu d'un temps : la run part, et sa première salle s'ouvre sur le suivant.
        static IEnumerable EntrerDansLeCercle(ScenarioAmbiance.Scene s)
        {
            s.heros.Placer(s.salle.depart.position + Vector3.up * ScenarioAmbiance.hauteurDuHeros);
            Physics.SyncTransforms();
            double duree = ScenarioAmbiance.DureeDUnTemps(s);
            double temps = Math.Floor(ScenarioAmbiance.Instant(s) / duree);
            ScenarioAmbiance.PoserALInstant(s, (temps + PART_DE_L_ENTREE) * duree);
            yield return null;
            if (!s.run.Partie) throw new InvalidOperationException("le héros dans le cercle ne fait pas partir la run");
            if (s.salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("le héros dans le cercle ne lance pas la première salle : " + s.salle.Etat);
        }

        // Le héros à sa place, l'ennemi à mi-annonce, la caméra de trois quarts ; puis la photo est vérifiée.
        static IEnumerable Photographier(Camera camera, ScenarioAmbiance.Scene s, PoseurDuDecor poseur, string attendue)
        {
            PlacerLeHeros(s);
            if (s.salle.HerosDansLeCercle()) throw new InvalidOperationException("le héros se tient dans le cercle de départ");
            yield return null;
            foreach (var image in PoserLAnnonce(s)) yield return null;
            PoserLaCamera(camera);
            foreach (var image in ScenarioAmbiance.Attendre(IMAGES_DE_POSE)) yield return null;
            Verifier(camera, s, poseur, attendue);
        }

        static void PlacerLeHeros(ScenarioAmbiance.Scene s)
        {
            s.heros.Placer(new Vector3(PLACE_DU_HEROS.x, ScenarioAmbiance.hauteurDuHeros, PLACE_DU_HEROS.y));
            Physics.SyncTransforms();
        }

        // Pose un ennemi de contact au nord-est du héros ; l'horloge va au milieu du temps qui suit, il décide son attaque,
        // puis elle va au milieu de son annonce. Elle ne recule jamais.
        static IEnumerable PoserLAnnonce(ScenarioAmbiance.Scene s)
        {
            RetirerLAnnonce();
            annonce = ScenarioEnnemi.PoserUnContact(s.heros, s.horloge, new Vector3(1f, 0f, 1f), PART_DE_LA_PORTEE);
            if (annonce.Zone == null) throw new InvalidOperationException("l'ennemi fabriqué n'a pas sa zone du danger");
            Physics.SyncTransforms();
            double duree = ScenarioAmbiance.DureeDUnTemps(s);
            double temps = Math.Floor(ScenarioAmbiance.Instant(s) / duree);
            ScenarioAmbiance.PoserALInstant(s, (temps + PART_DE_L_ENTREE) * duree);
            yield return null;
            if (annonce.Automate.Etat != EtatDeLEnnemi.Annonce) throw new InvalidOperationException("l'ennemi n'annonce pas son coup : " + annonce.Automate.Etat);
            long debut = annonce.Automate.Attaque.Debut;
            ScenarioAmbiance.PoserALInstant(s, (debut + annonce.reglages.tempsDAnnonce / 2.0) * duree);
        }

        // Retire l'ennemi posé par la photo d'avant, et sa zone.
        static void RetirerLAnnonce()
        {
            if (annonce == null) return;
            if (annonce.Zone != null) Object.Destroy(annonce.Zone.gameObject);
            Object.Destroy(annonce.gameObject);
            annonce = null;
        }

        // La caméra a la rotation de trois quarts de la scène, à `DISTANCE_M` d'un point du quart nord-est du sol.
        static void PoserLaCamera(Camera camera)
        {
            var sol = ScenarioAmbiance.RenduDuSol().bounds;
            var cible = new Vector3(sol.center.x + sol.extents.x * PART_DE_LA_CIBLE, sol.max.y, sol.center.z + sol.extents.z * PART_DE_LA_CIBLE);
            var regard = Quaternion.Euler(INCLINAISON, CAP, 0f);
            camera.transform.SetPositionAndRotation(cible + regard * new Vector3(0f, 0f, -DISTANCE_M), regard);
        }

        // Le décor posé est celui que la donnée donne à `attendue`, au moins un feu est dans l'image, l'ennemi est à
        // mi-annonce et se voit, et aucun décor ne passe entre la caméra et l'ennemi, sa zone ou le héros.
        static void Verifier(Camera camera, ScenarioAmbiance.Scene s, PoseurDuDecor poseur, string attendue)
        {
            if (s.heros.Tombe) throw new InvalidOperationException("le héros est tombé");
            if (poseur.SalleEnCours != attendue) throw new InvalidOperationException("le décor posé est celui de « " + poseur.SalleEnCours + " » au lieu de « " + attendue + " »");
            var voulu = poseur.decor != null ? poseur.decor.DecorDe(attendue) : null;
            if (voulu == null) throw new InvalidOperationException("la donnée n'a pas de décor pour « " + attendue + " »");
            if (poseur.Racine == null || poseur.Places.Count != voulu.places.Length || poseur.Places.Where((p, i) => !ReferenceEquals(p, voulu.places[i])).Any())
                throw new InvalidOperationException("les places posées ne sont pas celles du décor de « " + attendue + " » : " + poseur.Places.Count + " posées pour " + voulu.places.Length);

            int feux = poseur.RendusDesFeux.Count(r => r != null && r.enabled && r.gameObject.activeInHierarchy && ScenarioAmbiance.SeVoit(camera, r.bounds.center));
            if (feux < FEUX_AU_MOINS) throw new InvalidOperationException(feux + " feu(x) du décor de « " + attendue + " » dans l'image au lieu de " + FEUX_AU_MOINS + " au moins");

            if (annonce == null || annonce.Automate.Etat != EtatDeLEnnemi.Annonce) throw new InvalidOperationException("l'ennemi n'est plus en annonce");
            var zone = annonce.Zone;
            if (zone == null || !zone.Visible) throw new InvalidOperationException("la zone de l'ennemi ne se voit pas à mi-annonce");
            float moitie = annonce.reglages.rayonDeLaZone / 2f;
            if (Mathf.Abs(zone.RayonDuRemplissage - moitie) > TOLERANCE_DE_L_ANNONCE)
                throw new InvalidOperationException("la zone n'est pas à moitié remplie : " + zone.RayonDuRemplissage + " m au lieu de " + moitie);
            if (annonce.CoupsResolus != 0) throw new InvalidOperationException("le coup a frappé pendant la pose");

            var points = new[]
            {
                ("l'ennemi qui annonce", annonce.transform.position),
                ("le centre de sa zone", zone.transform.position),
                ("le héros", s.heros.transform.position),
            };
            var origine = camera.transform.position;
            foreach (var (quoi, point) in points)
            {
                ScenarioAmbiance.VerifierQueCelaSeVoit(camera, quoi, point);
                var vers = point - origine;
                float longueur = vers.magnitude;
                var rayon = new Ray(origine, vers / longueur);
                foreach (var pose in poseur.Poses)
                {
                    if (!HabilleurStudio.Bornes(pose.gameObject, out var bornes)) continue;
                    if (bornes.IntersectRay(rayon, out float distance) && distance < longueur)
                        throw new InvalidOperationException(pose.name + " passe entre la caméra et " + quoi);
                }
            }
        }

        static T Retrouver<T>() where T : Object
        {
            var trouve = Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
