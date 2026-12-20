using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Larsen.Coeur;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // Le lieu, salle par salle (groupe « lieu » : `-larsenScenario lieu`), quatorze photos dans l'ordre de leur nom ; ce que
    // l'une laisse dans la scène, la suivante le reprend. Chaque photo montre, de trois quarts, la moitié nord-est du sol et le
    // décor posé au-delà, le héros et un ennemi de chaque type que la salle fait entrer (la run entière à la halte et au
    // boss), chacun à mi-annonce avec sa zone
    // (`CiblesDuLieu`), au sommet du battement : l'horloge est pile sur le premier temps d'une mesure, neige et feux compris.
    //   - « a-serie-1-salle-1 » à « l-serie-3-salle-4 » : la run part du cercle, puis la salle charge (`Charger`) chacun des
    //     douze fichiers de la run ; le héros se tient hors du cercle, la salle attend et aucune vague n'entre. Chaque salle
    //     pose un ennemi de chaque type que son fichier fait entrer (la première, un pillard seul) ; dans la première, aucun
    //     ennemi posé ne porte un corps d'essai, et le pillard porte le corps de Meshy que les réglages des modèles nomment.
    //   - « m-halte » : la relance clôt la run, qui repart du cercle et est menée jusqu'à sa halte, salles nettoyées et portes
    //     prises : l'étal, son feu et la veilleuse sont là. Aucun combat ne s'y joue : les ennemis et leurs zones se posent à
    //     l'écart de l'étal, de son feu et de la veilleuse, qui se tiennent sur le sol.
    //   - « n-boss » : la relance clôt la run et rend le cercle du boss ; le héros y entre, le combat s'engage et son morceau
    //     part. Le boss reste à son arrivée ; ses zones visibles sont lues comme des zones du danger.
    // Chaque scénario mesure la vue de sa photo (`LisibiliteDuLieu`) et échoue si une zone n'a aucun pixel, si une zone est
    // sous `contrasteMinimalDuDanger` ou un corps sous `contrasteMinimalDesCorps` contre le sol qui l'entoure, si un pixel du
    // décor (des murets dans une salle à enclos, et du feu de l'étal à la halte) couvre une cible, ou si un pixel hors des
    // zones est de la famille du danger ; il échoue aussi si le décor posé n'est pas celui du lieu, si l'ambiance n'est pas celle du lieu, son fondu fini, ou si le
    // battement n'est pas au sommet de la mesure. Dans une salle qui a un enclos (la première), il échoue aussi si ses murets
    // ne sont pas posés, si un bord reste allumé, si le sol n'a pas la matière de l'enclos, ou si l'écart de clarté entre le
    // sol et le champ de neige, mesuré sur la photo, est sous `contrasteDuSol` ; une autre salle échoue si des murets y sont
    // posés. Il écrit sa ligne de relevé dans `lieu--lisibilite.txt`, dans le dossier des
    // captures : la planche du propriétaire, une ligne par photo. L'horloge audio est figée sur une sortie muette et le temps
    // du jeu arrêté ; les ennemis posés ne lisent plus l'horloge une fois à mi-annonce. La run enregistre l'état du joueur dans
    // un fichier temporaire, jamais dans celui du jeu.
    static class ScenarioLieu
    {
        const string GROUPE = "lieu";
        const string PLANCHE = "lieu--lisibilite.txt";
        const int IMAGES_DE_POSE = 6;
        const int IMAGES_POUR_ENTRER = 8;
        // La vue : la rotation de trois quarts de la scène, à cette distance de la cible, un point du quart nord-est du sol,
        // pour montrer le sol, le héros, les ennemis et le décor au-delà des bords du fond.
        const float INCLINAISON = 50f;
        const float CAP = 45f;
        const float DISTANCE_M = 38f;
        const float PART_DE_LA_CIBLE = 0.6f;
        // Le héros se tient là, au nord-est du centre, hors du cercle de départ et de celui du boss.
        static readonly Vector2 PLACE_DU_HEROS = new Vector2(2f, 2f);
        // Le héros entre dans un cercle à cette part de temps après le temps en cours : au milieu d'un temps.
        const double PART_DE_L_ENTREE = 1.5;
        // Les ennemis décident leur coup à cette part de temps après le temps en cours.
        const double DECISION_APRES = 1.5;
        // Le rayon pris par le boss quand son corps n'en dit rien.
        const float RAYON_DU_BOSS_M = 1.5f;
        const float TOLERANCE_DU_BATTEMENT = 1e-4f;
        const string NOM_DU_CHAMP = "Champ de neige";

        static CiblesDuLieu cibles;
        static string dossierDuJoueur;

        [ScenarioDeCapture(GROUPE, "a-serie-1-salle-1")]
        static IEnumerator S11(Camera camera) => PremiereSalle(camera, "serie-1-salle-1");

        [ScenarioDeCapture(GROUPE, "b-serie-1-salle-2")]
        static IEnumerator S12(Camera camera) => SalleDeLaRun(camera, "serie-1-salle-2").GetEnumerator();

        [ScenarioDeCapture(GROUPE, "c-serie-1-salle-3")]
        static IEnumerator S13(Camera camera) => SalleDeLaRun(camera, "serie-1-salle-3").GetEnumerator();

        [ScenarioDeCapture(GROUPE, "d-serie-1-salle-4")]
        static IEnumerator S14(Camera camera) => SalleDeLaRun(camera, "serie-1-salle-4").GetEnumerator();

        [ScenarioDeCapture(GROUPE, "e-serie-2-salle-1")]
        static IEnumerator S21(Camera camera) => SalleDeLaRun(camera, "serie-2-salle-1").GetEnumerator();

        [ScenarioDeCapture(GROUPE, "f-serie-2-salle-2")]
        static IEnumerator S22(Camera camera) => SalleDeLaRun(camera, "serie-2-salle-2").GetEnumerator();

        [ScenarioDeCapture(GROUPE, "g-serie-2-salle-3")]
        static IEnumerator S23(Camera camera) => SalleDeLaRun(camera, "serie-2-salle-3").GetEnumerator();

        [ScenarioDeCapture(GROUPE, "h-serie-2-salle-4")]
        static IEnumerator S24(Camera camera) => SalleDeLaRun(camera, "serie-2-salle-4").GetEnumerator();

        [ScenarioDeCapture(GROUPE, "i-serie-3-salle-1")]
        static IEnumerator S31(Camera camera) => SalleDeLaRun(camera, "serie-3-salle-1").GetEnumerator();

        [ScenarioDeCapture(GROUPE, "j-serie-3-salle-2")]
        static IEnumerator S32(Camera camera) => SalleDeLaRun(camera, "serie-3-salle-2").GetEnumerator();

        [ScenarioDeCapture(GROUPE, "k-serie-3-salle-3")]
        static IEnumerator S33(Camera camera) => SalleDeLaRun(camera, "serie-3-salle-3").GetEnumerator();

        [ScenarioDeCapture(GROUPE, "l-serie-3-salle-4")]
        static IEnumerator S34(Camera camera) => SalleDeLaRun(camera, "serie-3-salle-4").GetEnumerator();

        // La première photo fige l'horloge, ouvre la planche et part du cercle, puis joue sa salle.
        static IEnumerator PremiereSalle(Camera camera, string nom)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            var s = ScenarioAmbiance.Retrouver();
            if (!s.run.Preparer()) throw new InvalidOperationException("la run ne peut pas se jouer : " + s.run.Refus);
            if (!s.boss.Preparer()) throw new InvalidOperationException("le boss ne peut pas se jouer : " + s.boss.Refus);
            if (s.run.Partie || s.boss.Engage || s.salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la scène n'est pas au départ : « a-serie-1-salle-1 » se joue avant toute entrée");

            // La run lit et enregistre l'état du joueur dans un fichier neuf, hors du jeu.
            dossierDuJoueur = Path.Combine(Path.GetTempPath(), "larsen-lieu-" + Guid.NewGuid().ToString("N"));
            s.run.UtiliserLeFichierDuJoueur(Path.Combine(dossierDuJoueur, FichierDuJoueur.NOM_DU_FICHIER));
            ScenarioAmbiance.hauteurDuHeros = s.heros.transform.position.y;
            File.WriteAllText(Path.Combine(Capture.DossierDesCaptures, PLANCHE), "");

            // Le morceau des salles repart sur une horloge audio figée, sans aucune source qui joue.
            Time.timeScale = 0f;
            ScenarioAmbiance.source = new ScenarioAmbiance.SourceAudioFigee { TempsDsp = 1 };
            s.horloge.FabriqueDesSorties = (rang, audio) => new ScenarioAmbiance.SortieMuette();
            s.horloge.UtiliserLesPreferences(new PreferencesDuTemps(s.horloge.reglages, null));
            if (!s.horloge.Demarrer(ScenarioAmbiance.source)) throw new InvalidOperationException("le morceau ne part pas");
            ScenarioAmbiance.source.TempsDsp = s.horloge.Depart + 2 * ScenarioAmbiance.DureeDUnTemps(s);
            yield return null;
            if (!s.horloge.Commence) throw new InvalidOperationException("le morceau n'a pas commencé");

            foreach (var image in SalleDeLaRun(camera, nom)) yield return null;
            ExigerLePillardDeMeshy(s);
        }

        // Dans la première salle, aucun ennemi posé ne porte un corps d'essai : chaque pillard (le type contact) porte le corps
        // que les réglages des modèles nomment pour lui, celui de Meshy, et il en faut au moins un.
        static void ExigerLePillardDeMeshy(ScenarioAmbiance.Scene s)
        {
            const string CONTACT = "contact";
            const string ESSAI = "-essai";
            var modeles = s.salle.catalogue != null ? s.salle.catalogue.modeles : null;
            string nomme = modeles != null ? modeles.DossierDuType(CONTACT) : null;
            if (string.IsNullOrEmpty(nomme) || nomme.EndsWith(ESSAI, StringComparison.Ordinal))
                throw new InvalidOperationException("les réglages des modèles donnent au contact le dossier « " + nomme + " », pas le pillard de Meshy");
            if (!cibles.Ennemis.Any(e => e != null && e.reglages.type == CONTACT)) throw new InvalidOperationException("aucun pillard n'est posé dans la première salle");
            foreach (var ennemi in cibles.Ennemis.Where(e => e != null))
            {
                var gestes = ennemi.GetComponent<GestesDeLEnnemi>();
                string porte = gestes != null && gestes.CorpsDuType != null && gestes.CorpsPose != null ? gestes.CorpsDuType.nom : null;
                if (porte == null || porte.EndsWith(ESSAI, StringComparison.Ordinal))
                    throw new InvalidOperationException("« " + ennemi.reglages.type + " », posé dans la première salle, porte « " + (porte ?? "aucun corps") + " », un corps d'essai ou aucun");
                if (ennemi.reglages.type == CONTACT && porte != nomme)
                    throw new InvalidOperationException("le pillard posé porte « " + porte + " », pas le corps de Meshy « " + nomme + " »");
            }
        }

        // La run partie du cercle (une fois), la salle charge le fichier `nom` de la run, le héros hors du cercle : elle
        // attend, sans vague, et le décor de ce fichier se pose. Puis la photo est posée et mesurée.
        static IEnumerable SalleDeLaRun(Camera camera, string nom)
        {
            var s = ScenarioAmbiance.Retrouver();
            if (ScenarioAmbiance.source == null) throw new InvalidOperationException("« a-serie-1-salle-1 » n'a pas figé l'horloge : « " + nom + " » se joue après lui");
            RetirerLesCibles();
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

            foreach (var image in Photographier(camera, s, nom, AmbianceDeLArene.Lieu.Salle)) yield return null;
        }

        [ScenarioDeCapture(GROUPE, "m-halte")]
        static IEnumerator Halte(Camera camera)
        {
            var s = ScenarioAmbiance.Retrouver();
            if (ScenarioAmbiance.source == null) throw new InvalidOperationException("« a-serie-1-salle-1 » n'a pas figé l'horloge : « m-halte » se joue après lui");
            RetirerLesCibles();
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
            var marchand = Object.FindFirstObjectByType<MarchandDeLaHalte>();
            if (marchand == null || !marchand.PlateauVisible || !marchand.FeuVisible || !marchand.VeilleuseVisible)
                throw new InvalidOperationException("la halte n'a pas son étal, son feu et sa veilleuse");

            foreach (var image in Photographier(camera, s, DecorDesSalles.HALTE, AmbianceDeLArene.Lieu.Halte)) yield return null;
            if (!s.run.EnHalte) throw new InvalidOperationException("la run a quitté la halte pendant la pose");
        }

        [ScenarioDeCapture(GROUPE, "n-boss")]
        static IEnumerator Boss(Camera camera)
        {
            var s = ScenarioAmbiance.Retrouver();
            if (ScenarioAmbiance.source == null || !s.run.EnHalte) throw new InvalidOperationException("« m-halte » n'a pas laissé la run à la halte : « n-boss » se joue après lui");
            RetirerLesCibles();
            yield return null;

            // La relance : la run est close, le cercle du boss revient. Le héros y entre : le combat s'engage, le morceau du
            // boss part sur la même horloge figée, depuis son premier échantillon.
            s.relance.Relancer();
            if (s.run.Partie) throw new InvalidOperationException("la relance ne clôt pas la run");
            if (!s.boss.CercleOuvert) throw new InvalidOperationException("la relance ne rend pas le cercle du boss");
            var cercle = s.boss.cercle.position;
            s.heros.Placer(new Vector3(cercle.x, ScenarioAmbiance.hauteurDuHeros, cercle.z));
            Physics.SyncTransforms();
            for (int i = 0; i < IMAGES_POUR_ENTRER && !s.boss.Engage; i++) yield return null;
            if (!s.boss.Engage) throw new InvalidOperationException("le héros dans le cercle du boss ne l'engage pas");
            if (s.horloge.ReglagesEnSections != s.boss.morceau) throw new InvalidOperationException("le morceau du boss ne remplace pas celui des salles");
            PlacerLeHeros(s);
            ScenarioAmbiance.source.TempsDsp = s.horloge.Depart;
            foreach (var image in ScenarioAmbiance.AttendreLaPremierePhase(s)) yield return null;

            try
            {
                foreach (var image in Photographier(camera, s, DecorDesSalles.BOSS, AmbianceDeLArene.Lieu.Boss)) yield return null;
            }
            finally
            {
                try
                {
                    if (Directory.Exists(dossierDuJoueur)) Directory.Delete(dossierDuJoueur, true);
                }
                catch (IOException)
                {
                    // Un fichier encore ouvert reste dans le dossier temporaire : la photo ne dépend pas de lui.
                }
            }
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
        }

        static void PlacerLeHeros(ScenarioAmbiance.Scene s)
        {
            s.heros.Placer(new Vector3(PLACE_DU_HEROS.x, ScenarioAmbiance.hauteurDuHeros, PLACE_DU_HEROS.y));
            Physics.SyncTransforms();
        }

        static void RetirerLesCibles()
        {
            cibles?.Retirer();
            cibles = null;
        }

        // La caméra a la rotation de trois quarts de la scène, à `DISTANCE_M` d'un point du quart nord-est du sol.
        static void PoserLaCamera(Camera camera)
        {
            var sol = ScenarioAmbiance.RenduDuSol().bounds;
            var cible = new Vector3(sol.center.x + sol.extents.x * PART_DE_LA_CIBLE, sol.max.y, sol.center.z + sol.extents.z * PART_DE_LA_CIBLE);
            var regard = Quaternion.Euler(INCLINAISON, CAP, 0f);
            camera.transform.SetPositionAndRotation(cible + regard * new Vector3(0f, 0f, -DISTANCE_M), regard);
            camera.aspect = (float)Capture.LARGEUR / Capture.HAUTEUR;
        }

        // Le héros à sa place, la caméra de trois quarts, un ennemi de chaque type à mi-annonce autour du héros, puis l'horloge
        // menée au premier temps de la mesure qui suit, le fondu fini ; la vue est alors vérifiée et mesurée.
        static IEnumerable Photographier(Camera camera, ScenarioAmbiance.Scene s, string decor, AmbianceDeLArene.Lieu lieu)
        {
            PlacerLeHeros(s);
            if (s.salle.HerosDansLeCercle()) throw new InvalidOperationException("le héros se tient dans le cercle de départ");
            PoserLaCamera(camera);
            yield return null;

            var sol = ScenarioAmbiance.RenduDuSol().bounds;
            double duree = ScenarioAmbiance.DureeDUnTemps(s);
            var lieuDesCibles = new CiblesDuLieu.Lieu
            {
                heros = s.heros,
                gestes = s.heros.GetComponent<GestesDuHeros>(),
                horloge = s.horloge,
                catalogue = s.salle.catalogue,
                camera = camera,
                sol = sol,
                hauteurDuHeros = ScenarioAmbiance.hauteurDuHeros,
                poserLeTemps = temps => ScenarioAmbiance.PoserALInstant(s, temps * ScenarioAmbiance.DureeDUnTemps(s)),
            };
            if (lieuDesCibles.gestes == null) throw new InvalidOperationException("le héros n'a pas de gestes : son corps ne se pose pas");
            if (s.boss.Combat != null && s.boss.Corps != null)
            {
                var corps = s.boss.Corps.transform.position;
                var controleur = s.boss.Corps.GetComponent<CharacterController>();
                lieuDesCibles.autresCorps.Add(new CiblesDuLieu.Rond { c = new Vector2(corps.x, corps.z), r = controleur != null ? controleur.radius : RAYON_DU_BOSS_M });
            }
            // À la halte, l'étal, son feu et la veilleuse se tiennent sur le sol : aucun ennemi ni aucune zone ne s'y pose.
            var marchand = Object.FindFirstObjectByType<MarchandDeLaHalte>();
            if (marchand != null && s.run.EnHalte)
                foreach (var objet in new[] { marchand.Plateau, marchand.Feu, marchand.Veilleuse != null ? marchand.Veilleuse.gameObject : null })
                    if (objet != null && objet.activeInHierarchy && HabilleurStudio.Bornes(objet, out var bornes))
                        lieuDesCibles.autresCorps.Add(new CiblesDuLieu.Rond { c = new Vector2(bornes.center.x, bornes.center.z), r = Mathf.Max(bornes.extents.x, bornes.extents.z) });
            double maintenant = Math.Floor(ScenarioAmbiance.Instant(s) / duree);
            // Une salle de la run pose les types que son fichier fait entrer ; la halte et le boss, ceux de la run.
            string fichierDeLaSalle = MesureDeLaCadence.DOSSIER_DES_SALLES + "/" + decor + ".txt";
            var types = lieu == AmbianceDeLArene.Lieu.Salle && File.Exists(fichierDeLaSalle)
                ? CiblesDuLieu.TypesDeLaSalle(s.salle.catalogue, Salle.LireFichier(fichierDeLaSalle))
                : CiblesDuLieu.TypesDeLaRun(s.salle.catalogue);
            cibles = CiblesDuLieu.Poser(lieuDesCibles, PLACE_DU_HEROS, types, true, 0, maintenant + DECISION_APRES);

            // Le premier temps d'une mesure, après le fondu : la forme du battement y vaut 1, accent compris.
            int parMesure = BattementDeLAmbiance.TempsParMesure(s.horloge);
            if (parMesure <= 0) throw new InvalidOperationException("le morceau ne dit pas ses temps par mesure : le premier temps d'une mesure n'existe pas");
            double apresLeFondu = ScenarioAmbiance.Instant(s) / duree + s.ambiance.reglages.dureeDuFondu / duree;
            long sommet = (long)Math.Ceiling(apresLeFondu / parMesure) * parMesure;
            foreach (var image in ScenarioAmbiance.Avancer(s, sommet * duree)) yield return null;
            foreach (var image in ScenarioAmbiance.Attendre(IMAGES_DE_POSE)) yield return null;
            PlacerLeHeros(s);

            Verifier(camera, s, decor, lieu, sommet, parMesure);
            Mesurer(camera, s, decor);
        }

        // Le décor posé, le lieu de l'ambiance, son fondu et le sommet du battement.
        static void Verifier(Camera camera, ScenarioAmbiance.Scene s, string decor, AmbianceDeLArene.Lieu lieu, long sommet, int parMesure)
        {
            if (s.heros.Tombe) throw new InvalidOperationException("le héros est tombé");
            var poseur = Object.FindFirstObjectByType<PoseurDuDecor>();
            if (poseur == null) throw new InvalidOperationException("la scène n'a pas de poseur du décor");
            if (poseur.SalleEnCours != decor || poseur.Racine == null) throw new InvalidOperationException("le décor posé est celui de « " + poseur.SalleEnCours + " » au lieu de « " + decor + " »");
            // L'enclos de la salle, s'il en a un : ses murets posés, les rendus des bords éteints, le sol dans sa matière.
            var enclos = poseur.decor.EnclosDe(decor);
            if (enclos != null)
            {
                if (poseur.EnclosPose != enclos) throw new InvalidOperationException("l'enclos de « " + decor + " » n'est pas posé");
                if (poseur.Murets.Count == 0 || poseur.RacineDesMurets == null) throw new InvalidOperationException("l'enclos de « " + decor + " » n'a aucun muret posé");
                if (poseur.bords == null || poseur.bords.GetComponentsInChildren<Renderer>().Any(r => r.enabled && r.GetComponentInParent<Porte>() == null))
                    throw new InvalidOperationException("un bord de « " + decor + " » reste allumé sous les murets");
                if (poseur.sol == null || poseur.sol.sharedMaterial != enclos.matiereDuSol) throw new InvalidOperationException("le sol de « " + decor + " » n'a pas la matière de son enclos");
            }
            else if (poseur.EnclosPose != null || poseur.Murets.Count > 0) throw new InvalidOperationException("« " + decor + " » n'a pas d'enclos, et des murets sont posés");
            ScenarioAmbiance.VerifierLeLieu(s, lieu);
            if (s.ambiance.PartDuFondu != 1f) throw new InvalidOperationException("le fondu n'est pas fini : " + s.ambiance.PartDuFondu);
            long temps = ScenarioAmbiance.TempsEnCours(s);
            if (temps != sommet || temps % parMesure != 0) throw new InvalidOperationException("le morceau est au temps " + temps + " au lieu du premier temps de mesure, " + sommet);
            var r = s.ambiance.reglages;
            float attendu = Mathf.Min(r.amplitudeDuBattement * (1 + r.accentDeLaMesure), r.amplitudeMaximale);
            if (Mathf.Abs(s.ambiance.Battement - attendu) > TOLERANCE_DU_BATTEMENT)
                throw new InvalidOperationException("le battement vaut " + s.ambiance.Battement + " au lieu de " + attendu + ", le sommet de la mesure");
            if (cibles == null || cibles.Ennemis.Count == 0) throw new InvalidOperationException("aucun ennemi n'est posé");
            foreach (var ennemi in cibles.Ennemis)
                if (ennemi.Automate.Etat != EtatDeLEnnemi.Annonce || ennemi.Zone == null || !ennemi.Zone.Visible || !(ennemi.Zone.RayonDuRemplissage > 0 || ennemi.Zone.LongueurDuRemplissage > 0))
                    throw new InvalidOperationException("l'ennemi « " + ennemi.reglages.type + " » n'est pas en annonce, sa zone visible et remplie en partie");
        }

        // Mesure la vue de la photo, écrit sa ligne sur la planche, et échoue sur la première faute de lisibilité.
        static void Mesurer(Camera camera, ScenarioAmbiance.Scene s, string decor)
        {
            var poseur = Object.FindFirstObjectByType<PoseurDuDecor>();
            // Le décor mesuré : les places et, dans une salle à enclos, ses murets : aucun ne doit recouvrir une cible.
            var rendusDuDecor = poseur.Racine.GetComponentsInChildren<Renderer>().ToList();
            if (poseur.RacineDesMurets != null) rendusDuDecor.AddRange(poseur.RacineDesMurets.GetComponentsInChildren<Renderer>());
            var marchand = Object.FindFirstObjectByType<MarchandDeLaHalte>();
            if (marchand != null && marchand.FeuVisible) rendusDuDecor.AddRange(marchand.Feu.GetComponentsInChildren<Renderer>());

            var aLire = new List<CibleALire>(cibles.Cibles);
            if (s.boss.Combat != null)
                foreach (var zone in s.boss.Zones)
                {
                    if (zone == null || !zone.Visible) continue;
                    var rendus = new Renderer[] { zone.RenduDuContour, zone.RenduDuRemplissage, zone.RenduDuTrait }.Where(x => x != null && x.enabled).ToArray();
                    if (rendus.Length > 0) aLire.Add(new CibleALire { nom = "du boss, " + zone.Nom, genre = GenreDeCible.Zone, rendus = rendus });
                }

            var sol = GameObject.Find("Sol");
            if (sol == null) throw new InvalidOperationException("la scène n'a pas de « Sol »");
            var champ = GameObject.Find(NOM_DU_CHAMP);
            if (champ == null) throw new InvalidOperationException("la scène n'a pas de « " + NOM_DU_CHAMP + " »");
            var danger = s.salle.catalogue.matiereDuDanger;
            if (danger == null) throw new InvalidOperationException("le catalogue n'a pas la matière du danger");
            var mesure = LisibiliteDuLieu.Mesurer(decor, null, camera, sol.GetComponentsInChildren<Renderer>(), rendusDuDecor, aLire, danger.GetColor("_BaseColor"),
                champ.GetComponentsInChildren<Renderer>());
            // Une salle qui a un enclos : son sol tient l'écart de clarté de la donnée sur le champ.
            if (poseur.EnclosPose != null) mesure.contrasteDuSolMinimal = poseur.decor.contrasteDuSol;
            string ligne = LisibiliteDuLieu.Ligne(mesure);
            File.AppendAllText(Path.Combine(Capture.DossierDesCaptures, PLANCHE), ligne + "\n");
            Debug.Log("LIEU : " + ligne);
            var r = s.ambiance.reglages;
            var fautes = LisibiliteDuLieu.Fautes(new[] { mesure }, r.contrasteMinimalDuDanger, r.contrasteMinimalDesCorps, new[] { decor });
            if (fautes.Count > 0) throw new InvalidOperationException("la vue de « " + decor + " » gêne la lecture :\n" + string.Join("\n", fautes));
        }
    }
}
