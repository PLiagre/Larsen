using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // Les salles de la run (groupe « salles-de-la-run » : `-larsenScenario salles-de-la-run`), trois photos dans l'ordre de
    // leur nom : la dernière vague de la salle 4 de chaque série, le jour où elle entre, lue dans
    // `Salles/Run/serie-<s>-salle-4.txt`.
    //   - « a-serie-1 » : la série qui présente, la salle 4 (le contact, seul, en plus grand nombre).
    //   - « b-serie-2 » : la série qui mêle, la salle 4 (le contact et le tireur).
    //   - « c-serie-3 » : la série qui presse, la salle 4 (les trois types).
    // La salle de la scène n'est ni modifiée ni jouée : elle est éteinte, et une copie de son objet (mêmes réglages,
    // catalogue, héros, morceau, cercle, entrées, matières, porte) lit le fichier de la série. Le héros entre dans le cercle ;
    // l'horloge audio est figée et le temps du jeu arrêté : les vagues se lisent sur l'horloge audio seule, qui avance
    // d'un coup jusqu'au départ de chaque vague, et tout ce qui est entré avant la dernière vague tombe avant que l'horloge
    // avance encore. Le bandeau et le panneau des commandes ne suivent que la copie, sans la run : ils la disent seule.
    // Personne ne marche, aucun coup ne frappe. La photo montre l'arène entière, de loin : ses quatre entrées et les
    // ennemis de la dernière vague, chacun à l'entrée que le fichier lui donne.
    static class ScenarioSallesDeLaRun
    {
        const string DOSSIER = "Assets/Larsen/Salles/Run/";
        const int SALLE_DE_LA_PHOTO = 4;
        const int IMAGES_DE_POSE = 10;
        const int FREQUENCE = 48000;
        // Le recul de la caméra le long de son axe de visée, celui de la photo de départ de la salle : les quatre coins du sol
        // tiennent dans l'image. Si un ennemi, posé à côté de son entrée, sort de l'image, la caméra recule de ce pas.
        const float DISTANCE_DE_L_ARENE_M = 56f;
        const float PAS_DE_RECUL_M = 4f;
        const int RECULS_AU_PLUS = 6;
        // Le temps du morceau au milieu duquel le héros entre dans le cercle.
        const int TEMPS_DE_L_ENTREE = 2;
        // L'écart toléré entre la place d'un ennemi et celle que son entrée et son rang lui donnent.
        const float TOLERANCE_M = 0.25f;

        sealed class SourceAudioFigee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        static SourceAudioFigee source;
        static ControleDeLaSalle origine;
        static ControleDeLaSalle copie;
        // La place où la scène a posé le héros, notée à la première photo.
        static Vector3 placeDuHeros;

        [ScenarioDeCapture("salles-de-la-run", "a-serie-1")]
        static IEnumerator SerieQuiPresente(Camera camera) => DerniereVague(camera, 1);

        [ScenarioDeCapture("salles-de-la-run", "b-serie-2")]
        static IEnumerator SerieQuiMele(Camera camera) => DerniereVague(camera, 2);

        [ScenarioDeCapture("salles-de-la-run", "c-serie-3")]
        static IEnumerator SerieQuiPresse(Camera camera) => DerniereVague(camera, 3);

        static IEnumerator DerniereVague(Camera camera, int serie)
        {
            string chemin = DOSSIER + "serie-" + serie + "-salle-" + SALLE_DE_LA_PHOTO + ".txt";
            var fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(chemin);
            if (fichier == null) throw new InvalidOperationException("la salle de la série " + serie + " n'est pas à " + chemin);
            var controle = Retrouver<ControleDuHeros>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var bandeau = Retrouver<BandeauDeLArene>();
            var panneau = Retrouver<PanneauDesCommandes>();

            Time.timeScale = 0f;
            if (source == null)
            {
                source = new SourceAudioFigee { TempsDsp = 1 };
                horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null));
                if (!horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
                horloge.Taire();
                origine = Retrouver<ControleDeLaSalle>();
                placeDuHeros = controle.transform.position;
            }
            // Le héros quitte le cercle de la photo d'avant : la salle copiée attend qu'il y entre.
            controle.Placer(placeDuHeros);
            Physics.SyncTransforms();
            double duree = 60.0 / horloge.reglages.tempo;

            // Ce que la photo d'avant a posé s'en va : la salle copiée, avec ses ennemis, et leurs zones.
            if (copie != null) Object.Destroy(copie.gameObject);
            copie = null;
            foreach (var zone in Object.FindObjectsByType<ZoneDuDanger>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (zone.ennemi == null || !zone.ennemi.EnReserve) Object.Destroy(zone.gameObject);

            // La copie de l'objet de la salle de la scène lit le fichier de la série ; la salle de la scène est éteinte, avec
            // son cercle, ses entrées et leurs repères, que la copie refait. Ce que la scène a posé à l'exécution dans la copie
            // (le cercle, les repères des entrées) est retiré : la copie le pose à son tour.
            var salle = Object.Instantiate(origine.gameObject).GetComponent<ControleDeLaSalle>();
            origine.gameObject.SetActive(false);
            foreach (var pose in salle.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name == "Repère" || r.name == "Cercle de départ").ToList())
                Object.Destroy(pose.gameObject);
            salle.fichier = fichier;
            salle.Sortir = () => { };
            copie = salle;
            salle.gameObject.SetActive(true);
            bandeau.salle = salle;
            bandeau.run = null;
            panneau.salle = salle;
            panneau.run = null;
            yield return null;
            yield return null;

            if (salle.Refus != null) throw new InvalidOperationException("la salle " + chemin + " est refusée : " + salle.Refus);
            if (salle.Donnees == null) throw new InvalidOperationException("la salle " + chemin + " n'est pas lue");
            if (salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la salle copiée n'attend pas au départ : " + salle.Etat);
            if (salle.EnnemisVivants != 0) throw new InvalidOperationException("un ennemi est dans la salle copiée avant son lancement");
            int vagues = salle.Donnees.Vagues.Count;

            // Le héros entre dans le cercle au milieu d'un temps : la salle s'ouvre sur le suivant.
            double temps = Math.Max(0, Math.Floor((source.TempsDsp - horloge.Depart) / duree)) + TEMPS_DE_L_ENTREE;
            controle.Placer(salle.depart.position + Vector3.up * controle.transform.position.y);
            Physics.SyncTransforms();
            source.TempsDsp = horloge.Depart + (temps + 0.5) * duree;
            yield return null;
            if (salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("le héros dans le cercle ne lance pas la salle : " + salle.Etat);

            // L'horloge avance d'un coup jusqu'au départ de la vague due par ses temps ; ce qui est entré avant la dernière
            // vague tombe avant qu'elle avance encore, pour que la photo ne montre que la dernière.
            for (int tour = 0; tour < vagues + vagues + 2 && salle.VaguesParties < vagues; tour++)
            {
                foreach (var ennemi in salle.Ennemis.ToList()) ennemi.Encaisser(controle.reglages, ennemi.reglages.pointsDeVie);
                yield return null;
                yield return null;
                if (salle.VaguesParties >= vagues) break;
                // Une vague vient d'entrer par les ennemis restants : elle tombe au tour suivant, avant que l'horloge avance.
                if (salle.EnnemisVivants > 0) continue;
                long reste = salle.TempsAvantLaProchaineVague;
                if (reste < 0) throw new InvalidOperationException("la vague " + (salle.VaguesParties + 1) + " de " + chemin + " n'attend que des ennemis tombés : elle ne part pas seule");
                temps = Math.Floor((source.TempsDsp - horloge.Depart) / duree) + reste;
                source.TempsDsp = horloge.Depart + (temps + 0.5) * duree;
                yield return null;
            }
            if (salle.VaguesParties != vagues) throw new InvalidOperationException("la dernière vague de " + chemin + " n'est pas entrée : " + salle.VaguesParties + " vagues sur " + vagues);

            var derniere = salle.Donnees.Vagues[vagues - 1].Ennemis.ToList();
            VerifierLesEnnemis(salle, derniere, chemin);

            // La caméra recule le long de son axe, jusqu'à ce que les quatre entrées et les ennemis tiennent dans l'image.
            float distance = DISTANCE_DE_L_ARENE_M;
            for (int recul = 0; recul <= RECULS_AU_PLUS; recul++, distance += PAS_DE_RECUL_M)
            {
                camera.transform.position = -camera.transform.forward * distance;
                if (TientDansLaPhoto(camera, salle, out _)) break;
            }
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (!TientDansLaPhoto(camera, salle, out string hors)) throw new InvalidOperationException(hors + " est hors de la photo, ou sous l'interface");
            VerifierLesEnnemis(salle, derniere, chemin);
            if (salle.VaguesParties != vagues) throw new InvalidOperationException("une vague est entrée ou repartie pendant la pose");
            if (salle.Cercle != null && salle.Cercle.enabled) throw new InvalidOperationException("le cercle de départ reste pendant le combat");
            if (salle.porte.Ouverte) throw new InvalidOperationException("la porte est ouverte alors que des ennemis vivent");
            if (controle.PointsDeVie != controle.reglages.pointsDeVie) throw new InvalidOperationException("le héros a perdu de la vie pendant la pose");
            bandeau.Actualiser();
            string attendue = ScenarioSalle.PhraseDuBandeau(null, string.Format(BandeauDeLArene.PHRASE_DE_LA_VAGUE, vagues, vagues));
            if (bandeau.Phrase != attendue) throw new InvalidOperationException("le bandeau ne dit pas « " + attendue + " » : « " + bandeau.Phrase + " »");
        }

        // Les ennemis vivants sont ceux de la dernière vague du fichier, dans l'ordre, chacun de son type et à l'entrée que le
        // fichier lui donne, écarté d'un cran par ennemi déjà posé à cette entrée.
        static void VerifierLesEnnemis(ControleDeLaSalle salle, List<Larsen.Coeur.EnnemiDeVague> attendus, string chemin)
        {
            if (salle.EnnemisVivants != attendus.Count)
                throw new InvalidOperationException(salle.EnnemisVivants + " ennemis vivants au lieu des " + attendus.Count + " de la dernière vague de " + chemin);
            var parEntree = new Dictionary<string, int>();
            for (int i = 0; i < attendus.Count; i++)
            {
                var demande = attendus[i];
                var ennemi = salle.Ennemis[i];
                if (demande.Entree == null) throw new InvalidOperationException("l'ennemi " + demande + " de " + chemin + " ne nomme pas son entrée");
                if (ennemi.reglages.type != demande.Type) throw new InvalidOperationException("l'ennemi " + (i + 1) + " est un " + ennemi.reglages.type + " au lieu d'un " + demande.Type);
                var entree = salle.entrees.FirstOrDefault(e => e.name == demande.Entree);
                if (entree == null) throw new InvalidOperationException("l'entrée " + demande.Entree + " n'est pas dans la scène");
                parEntree.TryGetValue(entree.name, out int rang);
                parEntree[entree.name] = rang + 1;
                var ecart = ennemi.transform.position - entree.position;
                ecart.y = 0;
                float attendu = rang * salle.reglages.ecartALEntree;
                if (Mathf.Abs(ecart.magnitude - attendu) > TOLERANCE_M)
                    throw new InvalidOperationException("l'ennemi " + demande + " est à " + ecart.magnitude + " m de son entrée au lieu de " + attendu + " m");
            }
        }

        // Les quatre entrées et chaque ennemi vivant tombent dans la photo, hors de l'interface ; sinon `hors` nomme le premier
        // qui n'y tombe pas.
        static bool TientDansLaPhoto(Camera camera, ControleDeLaSalle salle, out string hors)
        {
            var heros = salle.heros;
            var interfaceDuHeros = ReperesAuBord.RectanglesDeLInterface(heros.reglages, heros.horloge != null ? heros.horloge.couches : null,
                salle.ReglagesDuButin, salle.Emplacements, Capture.LARGEUR, Capture.HAUTEUR);
            var points = salle.entrees.Select(e => ("l'entrée " + e.name, e.position))
                .Concat(salle.Ennemis.Select(e => ("l'ennemi " + e.reglages.type, e.transform.position)));
            foreach (var (nom, point) in points)
            {
                var place = ReperesAuBord.Placer(camera, Capture.LARGEUR, Capture.HAUTEUR, point, salle.reglages.tailleDUnRepereAuBord,
                    salle.reglages.margeDesReperesAuBord, interfaceDuHeros);
                if (!place.Visible)
                {
                    hors = nom;
                    return false;
                }
            }
            hors = null;
            return true;
        }

        static T Retrouver<T>() where T : Object
        {
            var trouve = Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
