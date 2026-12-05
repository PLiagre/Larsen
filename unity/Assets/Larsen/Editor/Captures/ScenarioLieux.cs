using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // Les lieux de la run et leur borne (groupe « lieux » : `-larsenScenario lieux`), quatre photos dans l'ordre de leur nom ;
    // ce que l'une laisse dans la scène, la suivante le reprend. La scène, la run, la borne, la carte du butin, l'ambiance, le
    // morceau, la salle et le marchand sont ceux du jeu : le lieu change par `BorneDesLieux.Changer`, le chemin du bouton
    // d'équipement, et les ennemis sont fabriqués par le catalogue du jeu. Le fichier du joueur est celui du lancement : la
    // run part à la fonderie. Les lieux et la borne sont gelés hors du build : « 1-borne » reprend d'abord le fichier de run
    // complet et le fichier d'objets à genres (« FichiersComplets »).
    //   - « 1-borne » : à la fonderie, le héros est posé à côté de la borne des lieux, qu'il a à portée, hors du cercle de
    //     départ. La carte du butin se voit et dit exactement deux lignes : « orgues », puis les touches du bouton d'équipement
    //     suivies de « : changer de lieu ». La caméra montre la borne entière, le héros et la carte, sans que le héros cache la
    //     borne ni que la carte couvre un sujet. L'horloge audio est figée sur une sortie muette, le temps du jeu arrêté.
    //   - « 2-arene-orgues » : le lieu change par la borne, puis le fondu se finit sur l'horloge audio, un temps par image. La
    //     run est aux Orgues, leur morceau joue, l'ambiance est la leur, son fondu est fini, et la lumière a la couleur de leur
    //     salle ; la carte dit que la borne mène maintenant à la fonderie. La caméra montre l'arène : la borne, le cercle de
    //     départ, le cercle du boss (qui y mène au sonneur) et le héros.
    //   - « 3-combat » : le héros entre dans le cercle, la run part aux Orgues et charge une de leurs salles (« orgues-1-… ») ;
    //     le héros revient à sa place de départ. Un rôdeur et un mortier sont pris au même instant à mi-annonce, comme dans la
    //     photo « 4-cinq-silhouettes » du groupe « orgues » : leurs zones sont à moitié remplies, et le héros est dans les deux.
    //     Aucun ennemi de la salle n'est entré, aucun coup n'a frappé.
    //   - « 4-halte » : les ennemis posés partent, la première série est jouée jusqu'à la halte, où l'étal est dressé. La caméra
    //     montre l'étal et le héros. L'ambiance est celle de la halte des Orgues, son fondu fini.
    // Chaque photo échoue si la run n'est pas au lieu attendu (la fonderie pour la première, les Orgues ensuite) ; à partir de
    // la deuxième, si la lumière n'a pas la couleur des Orgues pour son moment (salle, ou halte pour la dernière), si son fondu
    // n'est pas fini, ou si le morceau qui joue n'est pas celui des Orgues ; et si un sujet sort de l'image : la borne, le
    // héros, la carte, les deux ennemis et leurs zones, l'étal. L'horloge audio est figée et le temps du jeu arrêté : rien ne
    // dépend de la cadence de la capture.
    static class ScenarioLieux
    {
        const string FONDERIE = "fonderie";
        const string ORGUES = "orgues";
        const string SALLES_DES_ORGUES = "orgues-1-";
        const string LIGNE_DES_TOUCHES = " : changer de lieu";
        const int IMAGES_POUR_ENTRER = 8;
        // Le héros entre dans le cercle à cette part de temps après le temps en cours : au milieu d'un temps.
        const double PART_DE_L_ENTREE = 1.5;
        // Le plus de temps que l'horloge avance, un par image, avant que le fondu ou le départ du morceau soit déclaré bloqué.
        const int TEMPS_MAX = 64;
        // Le héros se tient à cette part du rayon du butin de la borne, à sa gauche : à portée, hors du cercle de départ, et sans
        // cacher la borne.
        const float PART_DU_RAYON = 0.65f;
        // La borne et le héros se voient de près : la caméra recule depuis cette distance.
        const float DISTANCE_MIN_DE_LA_BORNE_M = 7f;
        // L'arène se voit de plus loin : la caméra recule depuis cette distance, pas à pas, jusqu'à la plus grande, pour que la
        // carte ne cache aucun sujet.
        const float DISTANCE_MIN_DE_L_ARENE_M = 14f;
        const float DISTANCE_MAX_DE_L_ARENE_M = 46f;
        const float PAS_DE_RECUL_M = 1f;
        const float TOLERANCE_DE_LA_COULEUR = 1e-3f;
        const float TOLERANCE_DU_DISQUE = 0.01f;

        // L'ambiance de la fonderie, celle de la scène au départ ; ce que « 1-borne » laisse à « 2-arene-orgues ».
        static ReglagesDeLAmbiance ambianceDeLaFonderie;
        static readonly List<ControleDeLEnnemi> fabriques = new List<ControleDeLEnnemi>();
        static ControleDeLEnnemi mortier;
        static ControleDeLEnnemi rodeur;

        // ----- les scénarios -----

        [ScenarioDeCapture("lieux", "1-borne")]
        static IEnumerator Borne(Camera camera)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            var mannequin = Object.FindFirstObjectByType<Mannequin>();
            if (mannequin != null) mannequin.gameObject.SetActive(false);
            var s = ScenarioAmbiance.Retrouver();
            var borne = Retrouver<BorneDesLieux>();
            var carte = Retrouver<CarteDuButin>();
            if (borne.run != s.run || borne.heros != s.heros) throw new InvalidOperationException("la borne des lieux ne suit pas la run et le héros de la scène");
            if (carte.borne != borne) throw new InvalidOperationException("la carte du butin ne lit pas la borne des lieux de la scène");
            if (!s.run.Preparer()) throw new InvalidOperationException("la run ne peut pas se jouer : " + s.run.Refus);
            if (s.run.Partie || s.salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la run est déjà partie : « 1-borne » se joue depuis le départ de la scène");
            FichiersComplets.Reprendre();
            VerifierLeLieu(s, FONDERIE);
            if (s.run.LieuSuivant != ORGUES) throw new InvalidOperationException("la borne ne mène pas aux Orgues depuis la fonderie : elle mène à « " + s.run.LieuSuivant + " »");
            var place = s.run.PlaceDuLieu;
            if (place == null || place.ambiance == null || s.ambiance.reglages != place.ambiance) throw new InvalidOperationException("l'ambiance de la scène n'est pas celle de la fonderie au départ");
            ambianceDeLaFonderie = s.ambiance.reglages;
            ScenarioAmbiance.hauteurDuHeros = s.heros.transform.position.y;

            // Le morceau des salles repart sur une horloge audio figée, sans aucune source qui joue.
            Time.timeScale = 0f;
            var source = new ScenarioAmbiance.SourceAudioFigee { TempsDsp = 1 };
            ScenarioAmbiance.source = source;
            s.horloge.FabriqueDesSorties = (rang, audio) => new ScenarioAmbiance.SortieMuette();
            s.horloge.UtiliserLesPreferences(new PreferencesDuTemps(s.horloge.reglages, null));
            if (!s.horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");

            // La borne se dresse d'elle-même, sur l'image où le jeu l'a lue.
            foreach (var image in ScenarioAmbiance.Attendre(ScenarioOrgues.IMAGES_DE_POSE)) yield return null;
            if (!borne.enabled || !borne.Dressee || borne.Fut == null || borne.Tete == null || !borne.Fut.activeInHierarchy || !borne.Tete.activeInHierarchy)
                throw new InvalidOperationException("la borne des lieux n'est pas dressée à la fonderie");

            // Le héros se tient à sa gauche, à portée.
            var ou = borne.Position + Vector3.left * (borne.seuil.reglages.rayonDuButin * PART_DU_RAYON);
            ou.y = ScenarioAmbiance.hauteurDuHeros;
            s.heros.Placer(ou);
            Physics.SyncTransforms();
            var points = ScenarioOrgues.PointsDuHeros(s).Concat(PointsDeLaBorne(borne)).ToList();
            ScenarioOrgues.Cadrer(camera, points, DISTANCE_MIN_DE_LA_BORNE_M);
            foreach (var image in ScenarioAmbiance.Attendre(ScenarioOrgues.IMAGES_DE_POSE)) yield return null;
            carte.Actualiser();

            VerifierLeLieu(s, FONDERIE);
            if (s.heros.Tombe) throw new InvalidOperationException("le héros est tombé");
            if (!borne.Dressee || !borne.APortee()) throw new InvalidOperationException("le héros posé à côté de la borne ne l'a pas à portée");
            if (s.run.Partie || s.salle.HerosDansLeCercle()) throw new InvalidOperationException("le héros posé à côté de la borne est dans le cercle de départ");
            VerifierQueLaCarteSeVoit(carte);
            if (!carte.DevantLaBorne) throw new InvalidOperationException("la carte ne décrit pas la borne devant laquelle le héros se tient : « " + carte.Texte.Replace("\n", " / ") + " »");
            string touches = carte.Touches();
            if (string.IsNullOrEmpty(touches)) throw new InvalidOperationException("la carte ne dit aucune touche pour le bouton d'équipement");
            var lignes = carte.Texte.Split('\n');
            if (lignes.Length != 2 || lignes[0] != ORGUES || lignes[1] != touches + LIGNE_DES_TOUCHES)
                throw new InvalidOperationException("la carte dit « " + carte.Texte.Replace("\n", " / ") + " » au lieu de « " + ORGUES + " / " + touches + LIGNE_DES_TOUCHES + " »");
            foreach (var (quoi, point) in points) ScenarioAmbiance.VerifierQueCelaSeVoit(camera, quoi, point);
            VerifierQueLaCarteNeCachePas(camera, carte, points);
            VerifierQueLeHerosNeCachePasLaBorne(camera, s, borne);
        }

        [ScenarioDeCapture("lieux", "2-arene-orgues")]
        static IEnumerator AreneOrgues(Camera camera)
        {
            var s = ScenarioAmbiance.Retrouver();
            var borne = Retrouver<BorneDesLieux>();
            var carte = Retrouver<CarteDuButin>();
            if (ambianceDeLaFonderie == null || ScenarioAmbiance.source == null || !borne.Dressee || s.run.Partie)
                throw new InvalidOperationException("« 1-borne » n'a pas laissé la borne dressée à la fonderie, l'horloge figée : « 2-arene-orgues » se joue après lui");
            VerifierLeLieu(s, FONDERIE);
            if (s.ambiance.reglages != ambianceDeLaFonderie) throw new InvalidOperationException("l'ambiance de la scène n'est plus celle de la fonderie avant le changement de lieu");
            var orgues = ChargerLAmbianceDesOrgues();
            ScenarioOrgues.orgues = orgues;
            if (orgues == ambianceDeLaFonderie) throw new InvalidOperationException("l'ambiance de la fonderie est celle des Orgues : le changement de lieu ne change rien");
            var avant = (Vector4)ambianceDeLaFonderie.salle.couleurDeLaLumiere;
            var apres = (Vector4)orgues.salle.couleurDeLaLumiere;
            if (Vector4.Distance(avant, apres) < TOLERANCE_DE_LA_COULEUR) throw new InvalidOperationException("la lumière de la salle des Orgues est celle de la fonderie : la photo ne prouve rien");

            // Le bouton : la borne change de lieu, la run le dit, le morceau des Orgues joue et l'ambiance part vers la leur.
            if (!borne.Changer()) throw new InvalidOperationException("la borne ne change pas de lieu, le héros à portée : " + (borne.APortee() ? "la run refuse" : "il n'est plus à portée"));
            if (borne.Changements != 1) throw new InvalidOperationException("la borne compte " + borne.Changements + " changement(s) de lieu au lieu d'un");
            VerifierLeLieu(s, ORGUES);
            var place = s.run.PlaceDuLieu;
            if (place == null || place.morceau == null) throw new InvalidOperationException("les Orgues n'ont pas de morceau dans la scène");
            if (s.horloge.ReglagesEnSections != place.morceau) throw new InvalidOperationException("le morceau des Orgues ne joue pas après le changement de lieu");
            foreach (var image in ScenarioAmbiance.Attendre(ScenarioOrgues.IMAGES_DE_POSE)) yield return null;
            if (s.ambiance.reglages != orgues) throw new InvalidOperationException("l'ambiance de la scène ne prend pas celle des Orgues après le changement de lieu");
            if (!(s.ambiance.PartDuFondu < 1f)) throw new InvalidOperationException("le fondu vers la lumière des Orgues n'est pas parti : la lumière change d'un coup");

            // Le fondu se finit sur l'horloge audio : un temps par image, jusqu'au départ du morceau et à la fin du fondu.
            double duree = ScenarioAmbiance.DureeDUnTemps(s);
            for (int temps = 0; !(s.ambiance.PartDuFondu == 1f && s.horloge.Commence); temps++)
            {
                if (temps > TEMPS_MAX) throw new InvalidOperationException("le fondu vers les Orgues n'est pas fini après " + TEMPS_MAX + " temps : " + s.ambiance.PartDuFondu + ", morceau commencé : " + s.horloge.Commence);
                ScenarioAmbiance.PoserALInstant(s, ScenarioAmbiance.Instant(s) + duree);
                yield return null;
            }

            // L'arène : la borne, les cercles et le héros.
            var rayon = s.salle.reglages.rayonDuDepart;
            var points = ScenarioOrgues.PointsDuHeros(s)
                .Concat(PointsDeLaBorne(borne))
                .Concat(PointsDUnCercle("le cercle de départ", s.salle.depart.position, rayon))
                .Concat(PointsDUnCercle("le cercle du boss", s.boss.cercle.position, rayon))
                .ToList();
            CadrerHorsDeLaCarte(camera, carte, points);
            foreach (var image in ScenarioAmbiance.Attendre(ScenarioOrgues.IMAGES_DE_POSE)) yield return null;
            carte.Actualiser();

            ScenarioOrgues.VerifierLesOrgues(s, AmbianceDeLArene.Lieu.Salle);
            if (s.heros.Tombe) throw new InvalidOperationException("le héros est tombé");
            if (s.run.Partie) throw new InvalidOperationException("la run est partie pendant le changement de lieu");
            if (!borne.Dressee) throw new InvalidOperationException("la borne est retirée après le changement de lieu");
            if (s.salle.Cercle == null || !s.salle.Cercle.enabled) throw new InvalidOperationException("le cercle de départ de la salle n'est pas allumé");
            // La borne mène maintenant au lieu d'où l'on vient : la carte se refait tout de suite.
            if (!carte.DevantLaBorne || carte.Texte.Split('\n')[0] != s.run.LieuSuivant || s.run.LieuSuivant != FONDERIE)
                throw new InvalidOperationException("la carte ne dit pas que la borne mène à la fonderie : « " + carte.Texte.Replace("\n", " / ") + " »");
            foreach (var (quoi, point) in points) ScenarioAmbiance.VerifierQueCelaSeVoit(camera, quoi, point);
            VerifierQueLaCarteNeCachePas(camera, carte, points);
        }

        [ScenarioDeCapture("lieux", "3-combat")]
        static IEnumerator Combat(Camera camera)
        {
            var s = ScenarioAmbiance.Retrouver();
            if (ScenarioOrgues.orgues == null || ScenarioAmbiance.source == null || s.run.Partie)
                throw new InvalidOperationException("« 2-arene-orgues » n'a pas laissé la run aux Orgues avant son départ : « 3-combat » se joue après lui");
            ScenarioOrgues.VerifierLesOrgues(s, AmbianceDeLArene.Lieu.Salle);
            fabriques.Clear();
            double duree = ScenarioAmbiance.DureeDUnTemps(s);

            // Le héros entre dans le cercle au milieu d'un temps : la run part, et sa première salle s'ouvre sur le suivant.
            var depart = s.salle.depart.position;
            s.heros.Placer(new Vector3(depart.x, ScenarioAmbiance.hauteurDuHeros, depart.z));
            Physics.SyncTransforms();
            ScenarioAmbiance.PoserALInstant(s, (Math.Floor(ScenarioAmbiance.Instant(s) / duree) + PART_DE_L_ENTREE) * duree);
            for (int i = 0; i < IMAGES_POUR_ENTRER && !(s.run.Partie && s.salle.Etat == EtatDeLaSalle.Combat); i++) yield return null;
            if (!s.run.Partie) throw new InvalidOperationException("le héros dans le cercle ne fait pas partir la run");
            VerifierLeLieu(s, ORGUES);
            string chargee = s.run.Run.Salle;
            if (!chargee.StartsWith(SALLES_DES_ORGUES, StringComparison.Ordinal)) throw new InvalidOperationException("la première salle chargée est « " + chargee + " » : ce n'est pas une salle des Orgues (« " + SALLES_DES_ORGUES + "… »)");
            if (s.salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("le héros dans le cercle ne lance pas la première salle : " + s.salle.Etat);

            // Le héros revient à sa place de départ : de là, les deux ennemis se posent dans l'arène, comme au groupe « orgues ».
            s.heros.Placer(s.run.PlaceDeDepart);
            Physics.SyncTransforms();
            var catalogue = s.salle.catalogue;
            var fautes = catalogue.Fautes();
            if (fautes.Count > 0) throw new InvalidOperationException("le catalogue des ennemis est incomplet :\n" + string.Join("\n", fautes));
            var ici = s.heros.transform.position;
            var auSol = new Vector3(ici.x, 0, ici.z);

            // Le mortier, à droite du héros, décide le premier ; son attaque frappe sur un temps de son motif.
            var reglagesDuMortier = catalogue.Trouver(ScenarioOrgues.MORTIER);
            mortier = catalogue.Fabriquer(ScenarioOrgues.MORTIER, auSol + Vector3.right * (reglagesDuMortier.porteeDeDeclenchement * ScenarioOrgues.PART_DE_LA_PORTEE), s.heros, s.horloge, Vector3.left);
            fabriques.Add(mortier);
            mortier.Automate.Eveiller();
            Physics.SyncTransforms();
            duree = ScenarioAmbiance.DureeDUnTemps(s);
            long temps = (long)Math.Floor(ScenarioAmbiance.Instant(s) / duree) + ScenarioOrgues.TEMPS_D_AVANCE;
            ScenarioAmbiance.PoserALInstant(s, (temps + 0.5) * duree);
            foreach (var image in ScenarioAmbiance.Attendre(2)) yield return null;
            var duMortier = ScenarioOrgues.AttaqueAnnoncee(mortier);

            // Le rôdeur, à gauche, décide un temps après le début de l'annonce du mortier : son annonce d'un temps tombe alors au
            // milieu de celle du mortier, et les deux sont à moitié au même instant.
            ScenarioAmbiance.PoserALInstant(s, (duMortier.Debut + 0.5) * duree);
            var reglagesDuRodeur = catalogue.Trouver(ScenarioOrgues.RODEUR);
            rodeur = catalogue.Fabriquer(ScenarioOrgues.RODEUR, auSol + Vector3.left * (reglagesDuRodeur.porteeDeDeclenchement * ScenarioOrgues.PART_DE_LA_PORTEE_DU_RODEUR), s.heros, s.horloge, Vector3.right);
            fabriques.Add(rodeur);
            rodeur.Automate.Eveiller();
            Physics.SyncTransforms();
            foreach (var image in ScenarioAmbiance.Attendre(2)) yield return null;
            var duRodeur = ScenarioOrgues.AttaqueAnnoncee(rodeur);
            double milieu = (duMortier.Debut + duMortier.Frappe) / 2.0;
            if (Math.Abs((duRodeur.Debut + duRodeur.Frappe) / 2.0 - milieu) > 1e-9)
                throw new InvalidOperationException("les annonces du rôdeur (" + duRodeur.Debut + " → " + duRodeur.Frappe + ") et du mortier (" + duMortier.Debut + " → " + duMortier.Frappe + ") n'ont pas le même milieu");

            ScenarioAmbiance.PoserALInstant(s, milieu * duree);
            var points = ScenarioOrgues.PointsDuHeros(s).Concat(ScenarioOrgues.PointsDeLAnnonce(mortier)).Concat(ScenarioOrgues.PointsDeLAnnonce(rodeur)).ToList();
            ScenarioOrgues.Cadrer(camera, points);
            foreach (var image in ScenarioAmbiance.Attendre(ScenarioOrgues.IMAGES_DE_POSE)) yield return null;

            ScenarioOrgues.VerifierLesOrgues(s, AmbianceDeLArene.Lieu.Salle);
            VerifierLeLieu(s, ORGUES);
            if (s.heros.Tombe || s.heros.PointsDeVie != s.heros.reglages.pointsDeVie) throw new InvalidOperationException("le héros a reçu un coup pendant la pose : " + s.heros.PointsDeVie + " points de vie sur " + s.heros.reglages.pointsDeVie);
            if (s.salle.Etat != EtatDeLaSalle.Combat || s.salle.EnnemisVivants != 0 || s.salle.VaguesParties != 0)
                throw new InvalidOperationException("la salle « " + chargee + " » n'est pas à l'ouverture, sans ennemi : " + s.salle.Etat + ", " + s.salle.EnnemisVivants + " ennemi(s), " + s.salle.VaguesParties + " vague(s) partie(s)");
            if (fabriques.Count != 2) throw new InvalidOperationException("la photo n'a pas ses deux ennemis");
            VerifierQueLEnnemiEstSurLeSol("le mortier", mortier);
            VerifierQueLEnnemiEstSurLeSol("le rôdeur", rodeur);
            ScenarioOrgues.VerifierLaSilhouette(rodeur);
            ScenarioOrgues.VerifierLaSilhouette(mortier);
            ScenarioOrgues.VerifierLAnnonce(s, rodeur, catalogue);
            ScenarioOrgues.VerifierLAnnonce(s, mortier, catalogue);
            VerifierLeDisqueDuMortier(s, mortier);
            foreach (var (quoi, point) in points) ScenarioAmbiance.VerifierQueCelaSeVoit(camera, quoi, point);
        }

        [ScenarioDeCapture("lieux", "4-halte")]
        static IEnumerator Halte(Camera camera)
        {
            var s = ScenarioAmbiance.Retrouver();
            var marchand = Retrouver<MarchandDeLaHalte>();
            if (ScenarioOrgues.orgues == null || mortier == null || rodeur == null || !s.run.Partie || s.run.Run.Etat != EtatDeRun.EnSalle || s.salle.Etat != EtatDeLaSalle.Combat)
                throw new InvalidOperationException("« 3-combat » n'a pas laissé la run en salle avec ses deux ennemis posés : « 4-halte » se joue après lui");

            // Les ennemis posés par la photo d'avant partent, avec leurs zones, avant que l'horloge avance.
            foreach (var ennemi in fabriques)
                if (ennemi != null) Object.Destroy(ennemi.gameObject);
            fabriques.Clear();
            mortier = null;
            rodeur = null;
            foreach (var image in ScenarioAmbiance.Attendre(2)) yield return null;
            if (Object.FindObjectsByType<ControleDeLEnnemi>(FindObjectsSortMode.None).Length != 0 || Object.FindObjectsByType<ZoneDuDanger>(FindObjectsSortMode.None).Length != 0)
                throw new InvalidOperationException("un ennemi ou une zone du danger reste dans l'arène après le départ des ennemis de la photo d'avant");

            // La première série : chaque salle nettoyée, puis la porte de la halte quand elle est proposée, sinon la première.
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
            if (!s.run.EnHalte || !s.salle.EnHalte || s.salle.Etat != EtatDeLaSalle.Nettoyee) throw new InvalidOperationException("la porte de la dernière salle de la série ne mène pas à la halte : " + s.run.Run.Etat + ", " + s.salle.Etat);

            // À la halte, aucun ennemi n'est là ni n'entre ; le fondu passe sur l'horloge audio, un temps par image.
            double duree = ScenarioAmbiance.DureeDUnTemps(s);
            double temps = Math.Floor(ScenarioAmbiance.Instant(s) / duree);
            int tempsDuFondu = (int)Math.Ceiling(s.ambiance.reglages.dureeDuFondu / duree) + 1;
            for (int i = 0; i < tempsDuFondu; i++)
            {
                if (s.salle.EnnemisVivants != 0 || s.salle.VaguesParties != 0) throw new InvalidOperationException("un ennemi est entré à la halte au temps " + i);
                temps += 1;
                ScenarioAmbiance.PoserALInstant(s, temps * duree);
                yield return null;
            }
            foreach (var image in ScenarioAmbiance.Attendre(ScenarioOrgues.IMAGES_DE_POSE)) yield return null;

            // L'étal et le héros.
            if (!s.run.EnHalte) throw new InvalidOperationException("la run a quitté la halte");
            if (!marchand.Pose || marchand.Emplacements.Count == 0) throw new InvalidOperationException("la halte ne pose aucune place de l'étal : " + (marchand.Pose ? "étal vide" : "étal non posé"));
            if (!marchand.PlateauVisible) throw new InvalidOperationException("le plateau de l'étal ne se voit pas");
            var points = ScenarioOrgues.PointsDuHeros(s).ToList();
            foreach (string emplacement in marchand.Emplacements)
            {
                if (!marchand.FormeVisible(emplacement)) throw new InvalidOperationException("la place de « " + emplacement + " » ne montre pas son objet");
                points.Add(("la place de « " + emplacement + " » de l'étal", marchand.PositionDe(emplacement)));
                points.Add(("l'objet de « " + emplacement + " »", marchand.FormeDe(emplacement).transform.position));
            }
            ScenarioOrgues.Cadrer(camera, points);
            foreach (var image in ScenarioAmbiance.Attendre(ScenarioOrgues.IMAGES_DE_POSE)) yield return null;

            ScenarioOrgues.VerifierLesOrgues(s, AmbianceDeLArene.Lieu.Halte);
            if (s.heros.Tombe) throw new InvalidOperationException("le héros est tombé");
            if (s.salle.EnnemisVivants != 0 || s.salle.VaguesParties != 0 || Object.FindObjectsByType<ZoneDuDanger>(FindObjectsSortMode.None).Length != 0)
                throw new InvalidOperationException("un ennemi ou une zone du danger est dans la halte");
            foreach (var (quoi, point) in points) ScenarioAmbiance.VerifierQueCelaSeVoit(camera, quoi, point);
        }

        // ----- ce que les photos vérifient -----

        static void VerifierLeLieu(ScenarioAmbiance.Scene s, string attendu)
        {
            if (s.run.Lieu != attendu) throw new InvalidOperationException("la run est au lieu « " + s.run.Lieu + " » au lieu de « " + attendu + " »");
        }

        // L'ambiance des Orgues est dans le projet et ne laisse aucun champ à régler.
        static ReglagesDeLAmbiance ChargerLAmbianceDesOrgues()
        {
            var orgues = AssetDatabase.LoadAssetAtPath<ReglagesDeLAmbiance>(ScenarioOrgues.CHEMIN_DE_L_AMBIANCE);
            if (orgues == null) throw new InvalidOperationException("l'ambiance des Orgues n'est pas à " + ScenarioOrgues.CHEMIN_DE_L_AMBIANCE);
            var fautes = orgues.Fautes();
            if (fautes.Count > 0) throw new InvalidOperationException("l'ambiance des Orgues est incomplète : " + string.Join(" ; ", fautes));
            return orgues;
        }

        // La carte est à l'écran : sa toile, son fond et son texte sont allumés, et son rectangle tient dans la photo.
        static void VerifierQueLaCarteSeVoit(CarteDuButin carte)
        {
            var toile = carte.Toile;
            if (!carte.Visible || toile == null || !toile.enabled || !toile.gameObject.activeInHierarchy || carte.Fond == null || carte.Fond.color.a <= 0
                || carte.Affichage == null || !carte.Affichage.enabled || carte.Affichage.color.a <= 0 || string.IsNullOrEmpty(carte.Affichage.text))
                throw new InvalidOperationException("la carte n'est pas à l'écran");
            var r = CarteDuButin.Rectangle(carte.reglages, Capture.LARGEUR, Capture.HAUTEUR);
            if (!(r.width > 0) || !(r.height > 0) || r.xMin < 0 || r.yMin < 0 || r.xMax > Capture.LARGEUR || r.yMax > Capture.HAUTEUR)
                throw new InvalidOperationException("la carte " + r + " ne tient pas dans la photo");
        }

        // Aucun sujet de la photo ne passe sous la carte, quand elle se voit.
        // Cadre les points comme `ScenarioOrgues.Cadrer`, en reculant depuis des distances de plus en plus grandes jusqu'à ce
        // que la place de la carte n'en cache aucun : la carte se montre au coin de l'image, par-dessus l'arène.
        static void CadrerHorsDeLaCarte(Camera camera, CarteDuButin carte, List<(string quoi, Vector3 point)> points)
        {
            var r = CarteDuButin.Rectangle(carte.reglages, Capture.LARGEUR, Capture.HAUTEUR);
            for (float distance = DISTANCE_MIN_DE_L_ARENE_M; distance <= DISTANCE_MAX_DE_L_ARENE_M; distance += PAS_DE_RECUL_M)
            {
                ScenarioOrgues.Cadrer(camera, points, distance);
                bool cache = points.Any(p =>
                {
                    var e = ScenarioAmbiance.Ecran(camera, p.point);
                    return r.Contains(new Vector2(e.x * Capture.LARGEUR, e.y * Capture.HAUTEUR));
                });
                if (!cache) return;
            }
            throw new InvalidOperationException("aucune distance de " + DISTANCE_MIN_DE_L_ARENE_M + " à " + DISTANCE_MAX_DE_L_ARENE_M + " m ne montre l'arène sans que la carte en cache un sujet");
        }

        static void VerifierQueLaCarteNeCachePas(Camera camera, CarteDuButin carte, IEnumerable<(string quoi, Vector3 point)> points)
        {
            if (!carte.Visible) return;
            var r = CarteDuButin.Rectangle(carte.reglages, Capture.LARGEUR, Capture.HAUTEUR);
            foreach (var (quoi, point) in points)
            {
                var e = ScenarioAmbiance.Ecran(camera, point);
                if (r.Contains(new Vector2(e.x * Capture.LARGEUR, e.y * Capture.HAUTEUR))) throw new InvalidOperationException("la carte " + r + " cache : " + quoi);
            }
        }

        // Le héros ne passe pas devant la borne : leurs rectangles à l'écran, tirés de leurs volumes, ne se recouvrent pas.
        static void VerifierQueLeHerosNeCachePasLaBorne(Camera camera, ScenarioAmbiance.Scene s, BorneDesLieux borne)
        {
            var herosAEcran = RectangleDeLaPhoto(camera, s.heros.Corps.bounds);
            foreach (var forme in new[] { borne.Fut, borne.Tete })
            {
                var formeAEcran = RectangleDeLaPhoto(camera, forme.GetComponent<Renderer>().bounds);
                if (herosAEcran.Overlaps(formeAEcran)) throw new InvalidOperationException("le héros " + herosAEcran + " cache la borne " + formeAEcran);
            }
        }

        // L'ennemi est posé sur le sol de l'arène, non dans le vide.
        static void VerifierQueLEnnemiEstSurLeSol(string quoi, ControleDeLEnnemi ennemi)
        {
            var sol = ScenarioAmbiance.RenduDuSol().bounds;
            var p = ennemi.transform.position;
            if (p.x < sol.min.x || p.x > sol.max.x || p.z < sol.min.z || p.z > sol.max.z)
                throw new InvalidOperationException(quoi + " est posé hors du sol de l'arène : " + p + " pour un sol de " + sol.min + " à " + sol.max);
        }

        // Le disque du mortier est posé à son avancée, vers le héros, et loin devant lui : il ne touche pas son corps.
        static void VerifierLeDisqueDuMortier(ScenarioAmbiance.Scene s, ControleDeLEnnemi duMortier)
        {
            var r = duMortier.reglages;
            var attaque = duMortier.Automate.Attaque;
            var lui = new Vector2(duMortier.transform.position.x, duMortier.transform.position.z);
            float avancee = Vector2.Distance(attaque.Centre, lui);
            if (Mathf.Abs(avancee - r.avanceeDeLaZone) > TOLERANCE_DU_DISQUE) throw new InvalidOperationException("le disque du mortier est à " + avancee + " m de lui au lieu de son avancée, " + r.avanceeDeLaZone + " m");
            if (!(avancee > r.rayonDeLaZone + r.rayonDuCorps)) throw new InvalidOperationException("le disque du mortier touche son corps : on ne serait pas à l'abri collé à lui");
            var ici = s.heros.transform.position;
            var versLeHeros = new Vector2(ici.x, ici.z) - lui;
            if (Vector2.Angle(attaque.Centre - lui, versLeHeros) > 1f) throw new InvalidOperationException("le disque du mortier n'est pas posé vers le héros");
        }

        // ----- la vue -----

        // Les huit coins de la forme dressée de la borne : son fût et sa tête.
        static IEnumerable<(string quoi, Vector3 point)> PointsDeLaBorne(BorneDesLieux borne)
        {
            foreach (var forme in new[] { borne.Fut, borne.Tete })
            {
                var volume = forme.GetComponent<Renderer>().bounds;
                for (int i = 0; i < 8; i++)
                    yield return ("la borne", volume.center + Vector3.Scale(volume.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
            }
        }

        // Le centre et quatre points du bord d'un disque posé au sol.
        static IEnumerable<(string quoi, Vector3 point)> PointsDUnCercle(string quoi, Vector3 centre, float rayon)
        {
            yield return (quoi, centre);
            foreach (var cote in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                yield return (quoi, centre + cote * rayon);
        }

        // Le plus petit rectangle de la photo, en pixels depuis le coin bas gauche, qui contient les huit coins du volume.
        static Rect RectangleDeLaPhoto(Camera camera, Bounds volume)
        {
            float xMin = float.MaxValue, yMin = float.MaxValue, xMax = float.MinValue, yMax = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                var coin = volume.center + Vector3.Scale(volume.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var e = ScenarioAmbiance.Ecran(camera, coin);
                xMin = Mathf.Min(xMin, e.x * Capture.LARGEUR);
                xMax = Mathf.Max(xMax, e.x * Capture.LARGEUR);
                yMin = Mathf.Min(yMin, e.y * Capture.HAUTEUR);
                yMax = Mathf.Max(yMax, e.y * Capture.HAUTEUR);
            }
            return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        }

        static T Retrouver<T>() where T : Object
        {
            var trouve = Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
