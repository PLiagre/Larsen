using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Larsen.Captures
{
    // Les chiffres des dégâts (groupe « chiffres » : `-larsenScenario chiffres`), quatre photos dans l'ordre de leur nom ; ce
    // que l'une pose reste pour la suivante. Le temps du jeu est arrêté : un chiffre vit en secondes de jeu, il reste plein
    // pour la photo, et le scénario fait vieillir à la main ce qu'il veut montrer en train de monter.
    //   - « a-trois-coups-sur-le-mannequin » : la caméra approchée du héros et du mannequin, le héros lance la suite de
    //     trois coups d'un vrai coup chacun, hors du temps (l'horloge audio figée entre deux temps). Le nom du mannequin se
    //     tait, et les trois chiffres des dégâts vivent ensemble au-dessus de lui : les deux premiers à la taille et dans le
    //     blanc chaud des données, le troisième plus gros et doré, chacun un peu plus monté que le suivant. Chacun se pose à
    //     l'écran, dans la photo, hors du panneau des commandes et du reste de l'interface.
    //   - « b-coup-recu-sur-le-heros » : le héros reçoit le coup d'un pillard, sans en porter : « −10 », en rouge clair,
    //     au-dessus de lui, hors de l'interface, et la jauge de vie a un carré éteint.
    //   - « c-pillards-et-leurs-zones » : la première salle de la run lancée, ses pillards sortis de la neige, plusieurs
    //     d'entre eux annoncent leur coup : leur zone se voit au sol. La salle compte dix pillards en trois vagues (3, 3 et
    //     4) : la photo montre ceux qui vivent ensemble, quatre au plus. Un chiffre se pose sur chaque pillard, et un coup
    //     reçu au-dessus du héros : aucun chiffre montré ne coupe une zone qui se voit ni un rectangle de l'interface. Les
    //     dix pillards de la salle jouée en entier, image par image, sont la preuve de `ChiffresDesDegatsTests`.
    //   - « d-pause-sur-les-chiffres » : la pause ouverte sur sa ligne « Chiffres des dégâts : affichés ».
    // Chaque scénario échoue s'il ne voit pas ce qu'il montre : un chiffre manquant, faux, hors de la photo ou sur une zone
    // ou l'interface, une cible hors de la photo, un état de la salle ou de la pause qui n'est pas celui de la photo.
    static class ScenarioChiffres
    {
        const int FREQUENCE = 48000;
        // Le temps du morceau au milieu duquel les coups partent : à un demi-temps de chaque temps, hors de toute fenêtre.
        const double TEMPS_DU_COUP = 4.5;
        const int IMAGES_DE_POSE = 10;
        const int IMAGES_MAX_POUR_TOUCHER = 300;
        // Le pas que le scénario donne au héros à chaque image, le temps du jeu figé : une image à soixante par seconde.
        const float PAS_DU_HEROS_S = 1f / 60f;
        // De combien le chiffre d'un coup a monté quand le suivant s'écrit, en part de sa durée : il reste dans sa première
        // moitié, pleine.
        const float PART_DE_VIE_ENTRE_DEUX_COUPS = 0.2f;
        // La caméra recule le long de son axe de visée depuis le milieu du héros et du mannequin, de cette distance : les
        // chiffres, de la taille d'un texte d'écran, s'y lisent sur la photo.
        const float DISTANCE_DE_LA_CAMERA_M = 10f;
        const float TOLERANCE_PX = ScenarioMannequin.TOLERANCE_PX;
        const int POINTS_DU_CONTOUR = 32;
        // Les zones qui se voient au moins ensemble pour que la photo des pillards montre un chiffre qui les évite.
        const int ZONES_AU_MOINS = 2;
        const string TYPE_DU_PILLARD = "contact";

        sealed class SourceAudioFigee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        // L'écart de la caméra de jeu au héros, relevé avant qu'elle approche, que le scénario des pillards lui rend.
        static Vector3 ecartDeJeu;
        static bool ecartDeJeuGarde;

        [ScenarioDeCapture("chiffres", "a-trois-coups-sur-le-mannequin")]
        static IEnumerator TroisCoupsSurLeMannequin(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var mannequin = Retrouver<Mannequin>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var panneau = Retrouver<PanneauDesCommandes>();
            var salle = Retrouver<ControleDeLaSalle>();
            var combo = Retrouver<ComboDuHeros>();
            var reglages = controle.reglages;
            var suite = reglages.suiteDeLAttaque;
            if (suite.Length < 3) throw new InvalidOperationException("la suite du héros n'a pas trois coups : " + suite.Length);
            if (mannequin.CoupsRecus != 0) throw new InvalidOperationException("le mannequin a déjà reçu un coup : « " + mannequin.Ecrit + " »");
            if (mannequin.Ecrit != Mannequin.NOM) throw new InvalidOperationException("le mannequin ne porte pas son nom avant le premier coup : « " + mannequin.Ecrit + " »");
            if (salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la salle n'attend pas au départ : " + salle.Etat);

            // L'horloge audio se fige entre deux temps, avec des préférences neuves sans fichier : aucun coup n'est sur le
            // temps, et les chiffres sont affichés quoi qu'ait choisi le joueur.
            Time.timeScale = 0f;
            var source = new SourceAudioFigee { TempsDsp = 1 };
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null));
            if (!horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
            horloge.Taire();
            source.TempsDsp = horloge.Depart + TEMPS_DU_COUP * (60.0 / horloge.reglages.tempo);
            if (!controle.ChiffresAffiches) throw new InvalidOperationException("les préférences de la capture cachent les chiffres des dégâts");

            // Le héros se tient à mi-chemin entre le contact des deux corps et le bout de la portée du premier coup, du côté
            // où il est ; la caméra de jeu, approchée, regarde le milieu du héros et du mannequin.
            ecartDeJeu = camera.transform.position - controle.transform.position;
            ecartDeJeuGarde = true;
            float contact = controle.Corps.radius + mannequin.Rayon;
            float bout = suite[0].portee + mannequin.Rayon;
            var versLeHeros = Vector3.ProjectOnPlane(controle.transform.position - mannequin.transform.position, Vector3.up);
            if (versLeHeros == Vector3.zero) versLeHeros = -Vector3.forward;
            var position = mannequin.transform.position + versLeHeros.normalized * ((contact + bout) / 2f);
            position.y = controle.transform.position.y;
            controle.Placer(position);
            camera.transform.position = (controle.transform.position + mannequin.transform.position) / 2f - camera.transform.forward * DISTANCE_DE_LA_CAMERA_M;
            Physics.SyncTransforms();
            yield return null;

            // Les trois coups de la suite, chacun pressé à la récupération du précédent ; le chiffre de chaque coup vieillit
            // d'une part de sa durée avant le suivant.
            for (int rang = 0; rang < 3; rang++)
            {
                var vers = mannequin.transform.position - controle.transform.position;
                if (!controle.Commander(ActionDuHeros.Attaque, new Vector2(vers.x, vers.z))) throw new InvalidOperationException("le coup " + (rang + 1) + " ne part pas");
                if (controle.Automate.AttaqueEnCours.rang != rang) throw new InvalidOperationException("la pression ne lance pas le coup " + (rang + 1) + " de la suite : " + controle.Automate.AttaqueEnCours.rang);
                int images = 0;
                while (mannequin.CoupsRecus == rang)
                {
                    if (++images > IMAGES_MAX_POUR_TOUCHER) throw new InvalidOperationException("le coup " + (rang + 1) + " n'a pas touché le mannequin en " + IMAGES_MAX_POUR_TOUCHER + " images");
                    controle.Avancer(PAS_DU_HEROS_S);
                    yield return null;
                }
                if (rang == 2) break;
                for (int i = 0; i < IMAGES_MAX_POUR_TOUCHER && Coupant(controle.Automate.Etat); i++)
                {
                    controle.Avancer(PAS_DU_HEROS_S);
                    yield return null;
                }
                controle.ChiffresFabriques.Avancer(PART_DE_VIE_ENTRE_DEUX_COUPS * reglages.DureeDuChiffre);
            }
            // Le héros finit son coup : il redevient libre.
            for (int i = 0; i < IMAGES_MAX_POUR_TOUCHER && controle.Automate.Etat != EtatDuHeros.Libre; i++)
            {
                controle.Avancer(PAS_DU_HEROS_S);
                yield return null;
            }
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (mannequin.CoupsRecus != 3) throw new InvalidOperationException("le mannequin a reçu " + mannequin.CoupsRecus + " coups au lieu de trois");
            if (mannequin.Ecrit.Length > 0 || (mannequin.Toile != null && mannequin.Toile.enabled))
                throw new InvalidOperationException("le mannequin touché écrit encore : « " + mannequin.Ecrit + " »");
            var chiffres = controle.ChiffresFabriques;
            if (chiffres == null) throw new InvalidOperationException("les coups n'écrivent aucun chiffre");
            var vivants = chiffres.Chiffres.Vivants;
            if (vivants.Count != 3) throw new InvalidOperationException(vivants.Count + " chiffres vivent ensemble au lieu de trois : " + string.Join(", ", vivants.Select(c => c.texte)));

            // Chaque chiffre dit les dégâts, à la taille et dans la teinte de son coup, et la cible touchée.
            for (int rang = 0; rang < 3; rang++)
            {
                var chiffre = vivants[rang];
                string texte = ChiffresALEcran.TexteDUnCoupPorte(suite[rang].degats);
                int taille = Mathf.RoundToInt(reglages.TailleDuChiffre * reglages.EchelleDuChiffreBornee(suite[rang].echelleDuChiffre));
                var couleur = suite[rang].chiffreDore ? reglages.couleurDuChiffreDore : reglages.couleurDuChiffre;
                if (chiffre.texte != texte) throw new InvalidOperationException("le chiffre du coup " + (rang + 1) + " dit « " + chiffre.texte + " » au lieu de « " + texte + " »");
                if (chiffre.taille != taille) throw new InvalidOperationException("le chiffre du coup " + (rang + 1) + " fait " + chiffre.taille + " points au lieu de " + taille);
                if (chiffre.couleur != couleur) throw new InvalidOperationException("le chiffre du coup " + (rang + 1) + " est " + chiffre.couleur + " au lieu de " + couleur);
                if (!ReferenceEquals(chiffre.cible, mannequin)) throw new InvalidOperationException("le chiffre du coup " + (rang + 1) + " n'est pas posé sur le mannequin");
            }
            if (!(vivants[2].taille > vivants[0].taille)) throw new InvalidOperationException("le troisième chiffre n'est pas plus gros que le premier");
            if (vivants[2].couleur == vivants[0].couleur) throw new InvalidOperationException("le troisième chiffre n'a pas la teinte du premier : il ne se reconnaît pas à son or");
            if (!(vivants[0].Age > vivants[1].Age && vivants[1].Age > vivants[2].Age)) throw new InvalidOperationException("les chiffres n'ont pas monté l'un après l'autre");

            VerifierLaPose(camera, controle, mannequin.transform.position, vivants, InterfaceDeLEcran(controle, salle, horloge, panneau));
            combo.Remettre();
        }

        [ScenarioDeCapture("chiffres", "b-coup-recu-sur-le-heros")]
        static IEnumerator CoupRecuSurLeHeros(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var panneau = Retrouver<PanneauDesCommandes>();
            var salle = Retrouver<ControleDeLaSalle>();
            var jauge = Retrouver<JaugeDeVie>();
            var reglages = controle.reglages;
            var pillard = ReglagesDuPillard(salle);
            if (controle.ChiffresFabriques == null || controle.ChiffresFabriques.Chiffres.Poses == 0) throw new InvalidOperationException("« a-trois-coups-sur-le-mannequin » n'a posé aucun chiffre : « b-coup-recu-sur-le-heros » se joue après lui");
            if (controle.PointsDeVie != reglages.pointsDeVie) throw new InvalidOperationException("le héros a déjà perdu de la vie : " + controle.PointsDeVie);

            // Les chiffres du scénario d'avant s'effacent, et le pictogramme allumé par son dernier coup, que le temps figé
            // garderait : la photo ne montre que le coup reçu.
            controle.ChiffresFabriques.Vider();
            panneau.Avancer(reglages.DureeDeLAllumage);
            controle.Recevoir(pillard.degatsDuCoup, pillard.nomALEcran);
            // L'éclair blanc du coup reçu passe : le héros se voit tel qu'il est.
            controle.Avancer(reglages.dureeDeLEclairDuHeros);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            int perdus = reglages.pointsDeVie - controle.PointsDeVie;
            if (perdus <= 0) throw new InvalidOperationException("le coup du pillard n'a rien retiré au héros");
            if (jauge.MarquesAllumees != controle.PointsDeVie || jauge.Marques.Count - jauge.MarquesAllumees != perdus)
                throw new InvalidOperationException("la jauge a " + jauge.MarquesAllumees + " carrés allumés sur " + jauge.Marques.Count + " : il devrait en manquer " + perdus);
            var vivants = controle.ChiffresFabriques.Chiffres.Vivants;
            if (vivants.Count != 1) throw new InvalidOperationException(vivants.Count + " chiffres vivent après un seul coup reçu : " + string.Join(", ", vivants.Select(c => c.texte)));
            var chiffre = vivants[0];
            string attendu = ChiffresALEcran.TexteDUnCoupRecu(perdus, reglages.valeurDUnPointDeVie);
            if (chiffre.texte != attendu) throw new InvalidOperationException("le chiffre dit « " + chiffre.texte + " » au lieu de « " + attendu + " »");
            if (chiffre.couleur != reglages.couleurDuChiffreRecu) throw new InvalidOperationException("le chiffre est " + chiffre.couleur + " au lieu du rouge clair des coups reçus");
            if (!ReferenceEquals(chiffre.cible, controle)) throw new InvalidOperationException("le chiffre n'est pas posé sur le héros");

            VerifierLaPose(camera, controle, controle.transform.position, vivants, InterfaceDeLEcran(controle, salle, horloge, panneau));
        }

        [ScenarioDeCapture("chiffres", "c-pillards-et-leurs-zones")]
        static IEnumerator PillardsEtLeursZones(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var salle = Retrouver<ControleDeLaSalle>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var panneau = Retrouver<PanneauDesCommandes>();
            var reglages = controle.reglages;
            if (!ecartDeJeuGarde) throw new InvalidOperationException("« a-trois-coups-sur-le-mannequin » n'a pas relevé l'écart de la caméra de jeu : « c-pillards-et-leurs-zones » se joue après lui");
            if (salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la salle n'attend plus avant d'être lancée : " + salle.Etat);

            // La caméra reprend son écart de jeu, le héros se relève et ses chiffres s'effacent ; la première salle de la run
            // se lance, ses pillards sortent de la neige, et la deuxième vague en prend la place des premiers tombés : quatre
            // pillards autour du héros, deux d'entre eux annoncent leur coup, leur zone au sol.
            camera.transform.position = controle.transform.position + ecartDeJeu;
            controle.Soigner();
            controle.ChiffresFabriques?.Vider();
            var avant = ScenarioPremiereSalle.Marques(camera);
            while (avant.MoveNext()) yield return avant.Current;
            var plusieurs = ScenarioPremiereSalle.APlusieurs(camera);
            while (plusieurs.MoveNext()) yield return plusieurs.Current;

            var pillards = salle.Ennemis.Where(e => e.Touchable).ToList();
            if (pillards.Count < ZONES_AU_MOINS) throw new InvalidOperationException("la salle n'a que " + pillards.Count + " pillard(s) touchable(s) : la photo ne montrerait pas plusieurs zones");
            var visibles = pillards.Where(e => e.Zone != null && e.Zone.Visible).ToList();
            if (visibles.Count < ZONES_AU_MOINS) throw new InvalidOperationException(visibles.Count + " zone(s) se voient au sol, il en faut " + ZONES_AU_MOINS);
            panneau.Avancer(reglages.DureeDeLAllumage);

            // Un chiffre du coup que ce pillard recevrait sur chacun (les trois coups de la suite à tour de rôle, le troisième,
            // doré et plus gros, tombant sur un pillard dont le chiffre trouve sa place), et le coup d'un pillard reçu par le
            // héros.
            var suite = reglages.suiteDeLAttaque;
            var chiffres = controle.Chiffres;
            IReadOnlyList<ChiffreALEcran> vivants = chiffres.Chiffres.Vivants;
            bool doreMontre = false;
            for (int decalage = 0; decalage < suite.Length && !doreMontre; decalage++)
            {
                controle.Soigner();
                chiffres.Vider();
                for (int i = 0; i < pillards.Count; i++)
                {
                    var coup = suite[(i + decalage) % suite.Length];
                    chiffres.Porter(pillards[i], coup.degats, coup.echelleDuChiffre, coup.chiffreDore);
                }
                controle.Recevoir(ReglagesDuPillard(salle).degatsDuCoup);
                chiffres.Placer(camera, Capture.LARGEUR, Capture.HAUTEUR);
                doreMontre = vivants.Any(c => c.Montre && c.couleur == reglages.couleurDuChiffreDore);
            }
            if (!doreMontre) throw new InvalidOperationException("aucun chiffre doré ne trouve sa place sur un pillard : la photo ne montrerait pas le troisième coup");
            controle.Avancer(reglages.dureeDeLEclairDuHeros);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (vivants.Count != pillards.Count + 1)
                throw new InvalidOperationException(vivants.Count + " chiffres vivent au lieu de " + (pillards.Count + 1) + " (un par pillard et le coup reçu)");
            chiffres.Placer(camera, Capture.LARGEUR, Capture.HAUTEUR);
            var interfaceDeLEcran = InterfaceDeLEcran(controle, salle, horloge, panneau);
            var zones = visibles.Select(e => ZoneALEcran(camera, e)).ToList();
            var montres = vivants.Where(c => c.Montre).ToList();
            if (montres.Count < ZONES_AU_MOINS) throw new InvalidOperationException(montres.Count + " chiffre(s) se montrent sur " + vivants.Count + " : la photo ne prouverait rien");
            if (!montres.Any(c => c.texte.StartsWith("−", StringComparison.Ordinal))) throw new InvalidOperationException("le coup reçu ne s'écrit pas");

            // Aucun chiffre montré ne coupe une zone qui se voit, ni l'interface, ni ne sort de la photo.
            var fautes = ChiffresALEcran.Fautes(montres.Select(c => c.Rectangle).ToList(), zones, interfaceDeLEcran);
            foreach (var chiffre in montres)
            {
                var r = chiffre.Rectangle;
                if (r.xMin < -TOLERANCE_PX || r.yMin < -TOLERANCE_PX || r.xMax > Capture.LARGEUR + TOLERANCE_PX || r.yMax > Capture.HAUTEUR + TOLERANCE_PX)
                    fautes.Add("le chiffre « " + chiffre.texte + " » " + r + " sort de la photo");
            }
            foreach (var obstacle in chiffres.Obstacles)
                foreach (var chiffre in montres)
                    if (Mannequin.Coupe(chiffre.Rectangle, new[] { obstacle })) fautes.Add("le chiffre « " + chiffre.texte + " » coupe l'obstacle " + obstacle + " que le jeu a vu");
            if (fautes.Count > 0) throw new InvalidOperationException("des chiffres coupent une zone ou l'interface :\n" + string.Join("\n", fautes.Take(8)));

            int evites = vivants.Count(c => !c.Montre || Vector2.Distance(c.Rectangle.center, c.Voulu) > TOLERANCE_PX);
            Debug.Log("CAPTURE_CHIFFRES " + montres.Count + " chiffres montrés sur " + vivants.Count + ", " + visibles.Count + " zones visibles, " + evites + " chiffres déplacés ou tus pour les éviter");
        }

        [ScenarioDeCapture("chiffres", "d-pause-sur-les-chiffres")]
        static IEnumerator PauseSurLesChiffres(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var ecran = Retrouver<EcranDuTemps>();
            if (ecran.heros != controle) throw new InvalidOperationException("la pause ne suspend pas le héros de la scène");
            var preferences = horloge.Preferences;
            if (preferences == null || preferences.Chemin != null)
                throw new InvalidOperationException("les préférences de la capture ne sont pas des préférences neuves, sans fichier : le fichier du joueur changerait la photo");
            if (!preferences.ChiffresAffiches) throw new InvalidOperationException("les préférences de la capture cachent déjà les chiffres des dégâts");

            // Les chiffres du scénario d'avant s'effacent : la photo ne montre que la pause.
            controle.ChiffresFabriques?.Vider();
            ecran.Ouvrir(LigneDeLEcran.ChiffresDesDegats);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (!ecran.Ouvert) throw new InvalidOperationException("la pause n'est pas ouverte");
            if (ecran.Ligne != LigneDeLEcran.ChiffresDesDegats) throw new InvalidOperationException("la pause n'est pas sur la ligne « Chiffres des dégâts » : " + ecran.Ligne);
            string dit = ecran.NomDeLaLigne(LigneDeLEcran.ChiffresDesDegats).text;
            string attendu = "Chiffres des dégâts : " + EcranDuTemps.CHIFFRES_AFFICHES;
            if (!dit.Contains(attendu)) throw new InvalidOperationException("la ligne dit « " + dit + " » au lieu de « " + attendu + " »");
            if (!ecran.NomDeLaLigne(LigneDeLEcran.ChiffresDesDegats).gameObject.activeInHierarchy) throw new InvalidOperationException("la ligne des chiffres ne se voit pas");
            if (controle.ChiffresFabriques != null && controle.ChiffresFabriques.Chiffres.Vivants.Count != 0) throw new InvalidOperationException("des chiffres vivent sous la pause");
        }

        // Les chiffres `vivants` se posent sur la photo : chacun se montre, dans la photo, hors des zones qui se voient et de
        // chaque rectangle de l'interface ; la cible `ou` (au pied de ce qui est touché) et la tête du héros sont dans la
        // photo.
        static void VerifierLaPose(Camera camera, ControleDuHeros controle, Vector3 ou, IReadOnlyList<ChiffreALEcran> vivants, List<Rect> interfaceDeLEcran)
        {
            var chiffres = controle.ChiffresFabriques;
            chiffres.Placer(camera, Capture.LARGEUR, Capture.HAUTEUR);
            if (interfaceDeLEcran.Count == 0) throw new InvalidOperationException("l'interface n'a aucun rectangle : le contrôle ne prouve rien");
            var photo = new Rect(0, 0, Capture.LARGEUR, Capture.HAUTEUR);
            var corps = controle.Corps;
            var tete = controle.transform.position + Vector3.up * (corps.center.y + corps.height / 2);
            foreach (var (nom, point) in new[] { ("le pied de la cible", ou), ("la tête du héros", tete), ("le pied du héros", controle.transform.position) })
            {
                var vu = PanneauDesCommandes.PointALEcran(camera, Capture.LARGEUR, Capture.HAUTEUR, point);
                if (!photo.Contains(vu)) throw new InvalidOperationException(nom + " sort de la photo : " + vu);
            }
            var fautes = new List<string>();
            foreach (var chiffre in vivants)
            {
                if (!chiffre.Montre) { fautes.Add("le chiffre « " + chiffre.texte + " » ne trouve aucune place libre"); continue; }
                var r = chiffre.Rectangle;
                if (!(r.width > 0 && r.height > 0)) fautes.Add("le chiffre « " + chiffre.texte + " » est vide : " + r);
                if (r.xMin < -TOLERANCE_PX || r.yMin < -TOLERANCE_PX || r.xMax > Capture.LARGEUR + TOLERANCE_PX || r.yMax > Capture.HAUTEUR + TOLERANCE_PX)
                    fautes.Add("le chiffre « " + chiffre.texte + " » " + r + " sort de la photo de " + Capture.LARGEUR + " × " + Capture.HAUTEUR);
                foreach (var rectangle in interfaceDeLEcran)
                    if (ScenarioMannequin.Recouvrement(r, rectangle) > TOLERANCE_PX) fautes.Add("le chiffre « " + chiffre.texte + " » " + r + " coupe " + rectangle);
                if (Vector2.Distance(r.center, chiffre.Voulu) > controle.reglages.deplacementMaximalDuChiffre + TOLERANCE_PX)
                    fautes.Add("le chiffre « " + chiffre.texte + " » est à plus de " + controle.reglages.deplacementMaximalDuChiffre + " pixels de sa place voulue");
            }
            if (fautes.Count > 0) throw new InvalidOperationException("les chiffres sont mal posés :\n" + string.Join("\n", fautes));
        }

        // Les rectangles de l'interface sur l'écran de la photo : ceux de la salle de la scène (les jauges, la rangée du combo,
        // les cases, le bandeau, la rangée repliée), plus le panneau des commandes entier quand il se montre.
        static List<Rect> InterfaceDeLEcran(ControleDuHeros controle, ControleDeLaSalle salle, HorlogeDuMorceau horloge, PanneauDesCommandes panneau)
        {
            var liste = ReperesAuBord.RectanglesDeLInterface(controle.reglages, horloge.couches, salle.ReglagesDuButin, salle.Emplacements, Capture.LARGEUR, Capture.HAUTEUR,
                salle.ReglagesDeLaRun, salle.BarreDuBoss);
            if (panneau.Visible) liste.Add(panneau.RectangleALEcran);
            return liste;
        }

        // Le rectangle à l'écran du disque de la zone d'un ennemi : celui de trente-deux points de son bord, à sa hauteur.
        static Rect ZoneALEcran(Camera camera, ControleDeLEnnemi ennemi)
        {
            var r = ennemi.reglages;
            if (r.formeDeLaZone != FormeDeLaZone.Disque) throw new InvalidOperationException("la zone du pillard n'est pas un disque : le contrôle ne sait pas la projeter");
            var centre = ennemi.Zone.transform.position + Vector3.up * r.hauteurDeLaZone;
            var bas = Vector2.positiveInfinity;
            var haut = Vector2.negativeInfinity;
            for (int i = 0; i < POINTS_DU_CONTOUR; i++)
            {
                float angle = i * Mathf.PI * 2 / POINTS_DU_CONTOUR;
                var ecran = PanneauDesCommandes.PointALEcran(camera, Capture.LARGEUR, Capture.HAUTEUR, centre + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * r.rayonDeLaZone);
                bas = Vector2.Min(bas, ecran);
                haut = Vector2.Max(haut, ecran);
            }
            return Rect.MinMaxRect(bas.x, bas.y, haut.x, haut.y);
        }

        // Les réglages du pillard, lus au catalogue de la salle.
        static ReglagesDeLEnnemi ReglagesDuPillard(ControleDeLaSalle salle)
        {
            var reglages = salle.catalogue != null ? salle.catalogue.Trouver(TYPE_DU_PILLARD) : null;
            if (reglages == null) throw new InvalidOperationException("le catalogue de la salle ne connaît pas le pillard");
            return reglages;
        }

        // L'élan ou le coup d'une attaque, d'une spéciale ou d'un ultime : une pression d'attaque y serait refusée.
        static bool Coupant(EtatDuHeros etat) =>
            etat == EtatDuHeros.Elan || etat == EtatDuHeros.Coup || etat == EtatDuHeros.ElanDeLaSpeciale || etat == EtatDuHeros.CoupDeLaSpeciale
            || etat == EtatDuHeros.ElanDeLUltime || etat == EtatDuHeros.CoupDeLUltime;

        static T Retrouver<T>() where T : UnityEngine.Object
        {
            var trouve = UnityEngine.Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
