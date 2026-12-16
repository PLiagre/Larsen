using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // La première salle de la run, celle des pillards (groupe « premiere-salle » : `-larsenScenario premiere-salle`), six
    // photos dans l'ordre de leur nom ; ce que l'une pose reste pour la suivante. La salle est celle que nomme la ligne
    // « premiere » du fichier de la run, chargée dans la salle de la scène, la run débranchée, comme le bandeau et le panneau
    // des commandes : la salle se joue seule, et ses vagues entrent par ses entrées, rien n'est fabriqué à la main. Un point
    // se voit s'il tombe dans la photo hors de l'interface.
    //   - « 0-avant-le-cercle » : avant que le héros entre dans le cercle, le décor posé est celui de la salle du départ, un
    //     enclos : un muret au moins sur chacun de ses quatre bords, aucun rendu des bords allumé hors des portes, le sol de la
    //     matière de l'enclos, au moins une pierre dressée et un feu. La caméra garde sa rotation de jeu et recule depuis le
    //     centre du sol, assez pour que les quatre coins du sol, le milieu du haut du muret du milieu de chaque bord, la base et
    //     le haut de chaque pierre et chaque feu tiennent dans la photo. Chaque tronçon des quatre bords a un haut rendu à
    //     5 cm près de la hauteur de sa boîte. Le cadre de jeu de la caméra et le relevé du décor sont gardés pour la suite.
    //   - « a-marques » : la caméra reprend son cadre de jeu, et la première vague vient d'entrer, au milieu du temps de sa
    //     marque. Les pillards ne sont pas encore là : à chacune de leurs entrées du nord, une marque de la matière froide de
    //     la marque, jamais celle du danger, est posée sur la neige, et aucun corps ne se voit. La caméra recule depuis le milieu entre le cercle de départ et ces
    //     entrées, assez pour que le cercle et toutes les marques tiennent dans la photo.
    //   - « b-mi-sortie » : le même cadre, à la moitié de la sortie de la neige. Chaque pillard est à moitié hors du sol, sa
    //     marque encore dessous ; il n'est pas encore touchable.
    //   - « c-a-plusieurs » : avec la caméra de jeu, depuis le cercle. Deux pillards de la première vague sont tombés, la
    //     deuxième est sortie de la neige, et quatre pillards sont à leur place sur l'anneau autour du héros, écartés les uns des
    //     autres. Deux annoncent leur coup, leur zone du danger au sol ; les deux autres tournent autour du héros sans annoncer.
    //   - « d-porte-ouverte » : chaque pillard encore vivant tombe, vague après vague, jusqu'à ce que la salle soit nettoyée,
    //     sa porte ouverte et son effacement fini. La porte est dans le muret du nord, au-delà du centre du sol, et aucun muret
    //     ne mord sur elle. Le décor est celui de « 0-avant-le-cercle », objet par objet : rien n'est reposé ni détruit. La
    //     caméra reprend le cadre de la première photo, pour que les deux se comparent à l'œil, et la porte s'y voit.
    //   - « e-le-long-du-muret-sud » : le décor de la salle du départ est reposé s'il ne l'est plus, puis Brandr se tient à 1 m
    //     de la face intérieure du bord sud, près du milieu, la caméra de jeu à son écart habituel. Deux pillards armés sont de
    //     part et d'autre de lui, sur le sol jouable, leur coup annoncé et leur zone du danger au sol. La photo échoue si un
    //     muret passe entre la caméra et le centre de Brandr, si un tronçon du bord sud a un haut rendu à plus de 5 cm de la
    //     hauteur de sa boîte ou au-dessus d'elle, ou si le bord sud n'a aucun tronçon.
    // L'horloge audio est figée et le temps du jeu arrêté : la marque, la sortie, les vagues et les annonces, qui ne lisent que
    // l'horloge audio, ne dépendent pas de la cadence de la capture ; personne ne marche, aucun coup ne frappe, et chaque
    // photo est posée à l'instant du morceau qu'elle montre.
    static class ScenarioPremiereSalle
    {
        const int IMAGES_DE_POSE = 10;
        const int FREQUENCE = 48000;
        // Le temps du morceau au milieu duquel le héros entre dans le cercle : la salle s'ouvre sur le suivant.
        const int TEMPS_DE_L_ENTREE = 2;
        // Le milieu d'un temps, ou d'une durée.
        const double MOITIE = 0.5;
        // Le type de la salle des pillards, celui du catalogue, et les entrées du nord par où sa première vague entre.
        const string TYPE_DU_PILLARD = "contact";
        const string ENTREE_NORD_EST = "nord-est";
        const string ENTREE_NORD_OUEST = "nord-ouest";
        // La caméra recule le long de son axe de visée, de la distance minimale à la maximale, d'un pas.
        const float DISTANCE_MINIMALE_M = 12f;
        const float DISTANCE_MAXIMALE_M = 60f;
        const float PAS_DE_RECUL_M = 1f;
        // Un pillard à mi-sortie : sa part de la sortie tient dans cette plage.
        const float PART_MINIMALE_DE_LA_SORTIE = 0.25f;
        const float PART_MAXIMALE_DE_LA_SORTIE = 0.75f;
        // La sortie finie, la photo attend ce temps de plus avant de faire tomber les premiers pillards.
        const double APRES_LA_SORTIE = 0.5;
        // Les pillards qui décident à cet instant avant un temps entier annoncent depuis ce temps.
        const double AVANT_LE_TEMPS = 0.1;
        // L'instant de la photo, en part d'un temps avant la frappe la plus proche.
        const double AVANT_LA_FRAPPE = 0.25;
        // Un temps de plus pour que la deuxième vague, sortie de la neige, ait fini de sortir.
        const int TEMPS_DE_MARGE_APRES_LA_SORTIE = 1;
        // Les écarts tolérés sur les distances au sol, en mètres : un centimètre entre deux pillards, cinq autour du héros.
        const float TOLERANCE_ENTRE_PILLARDS_M = 0.01f;
        const float TOLERANCE_DE_LA_PORTEE_M = 0.05f;
        // Les vagues d'une salle partent au plus tard ce nombre de temps après son ouverture ; chaque vague en laisse quatre de
        // plus avant que le nettoyage soit déclaré en retard, plus les temps que la porte met à s'effacer.
        const int TEMPS_DE_L_OUVERTURE_AU_PLUS = 64;
        const int TEMPS_PAR_VAGUE_EN_PLUS = 4;
        // Un muret mord sur la porte quand leurs emprises au sol se recouvrent de plus que cet écart, en mètres : deux faces
        // qui se touchent ne se mordent pas.
        const float TOLERANCE_DU_RECOUVREMENT_M = 0.01f;
        // Le corps du bord sud sous la racine des bords, et la distance entre Brandr et sa face intérieure, en mètres.
        const string NOM_DU_CORPS_SUD = "Bord Sud";
        const float DISTANCE_AU_BORD_SUD_M = 1f;
        // Les pillards armés se posent à cette part de leur portée de déclenchement : ils frappent sans approcher.
        const float PART_DE_LA_PORTEE_DES_PILLARDS = 0.8f;
        // L'écart toléré, en mètres, entre le haut rendu d'un tronçon de muret (le haut de ses rendus au-dessus du sol) et la
        // hauteur de sa boîte, et ce dont un tronçon du bord sud peut la dépasser.
        const float TOLERANCE_DU_HAUT_DU_MURET_M = 0.05f;
        const float DEPASSEMENT_DU_HAUT_DU_MURET_M = 0.001f;
        const string DOSSIER_DES_SALLES_DE_LA_RUN = "Assets/Larsen/Salles/Run/";
        const string EXTENSION_D_UNE_SALLE = ".txt";

        sealed class SourceAudioFigee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        static SourceAudioFigee source;
        static Vector3 ecartDeJeu;
        static float hauteurDuHeros;
        static double duree;
        static long tempsDeLEntree;
        static Vector3 positionDuCadre;
        // Ce que « 0-avant-le-cercle » laisse : le cadre de jeu de la caméra avant qu'elle recule, son cadre de photo, et le
        // relevé du décor posé avec le nom de chaque objet relevé.
        static bool cadreDeJeuGarde;
        static Vector3 positionDeJeu;
        static Quaternion rotationDeJeu;
        static Vector3 positionDuCadreDuDecor;
        static List<Object> releveDuDecor;
        static List<string> nomsDuReleve;

        [ScenarioDeCapture("premiere-salle", "0-avant-le-cercle")]
        internal static IEnumerator AvantLeCercle(Camera camera)
        {
            var poseur = Retrouver<PoseurDuDecor>();
            positionDeJeu = camera.transform.position;
            rotationDeJeu = camera.transform.rotation;
            cadreDeJeuGarde = true;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            // Le décor posé est celui de la salle du départ, et c'est un enclos.
            Exiger(poseur.decor != null, "le poseur du décor n'a pas de décor des salles");
            string depart = poseur.decor.salleDuDepart;
            Exiger(!string.IsNullOrEmpty(depart), "le décor des salles ne nomme pas la salle du départ");
            Exiger(poseur.SalleEnCours == depart && poseur.Racine != null,
                "le décor posé est celui de « " + poseur.SalleEnCours + " » au lieu de la salle du départ, « " + depart + " »");
            var enclos = poseur.decor.EnclosDe(depart);
            Exiger(enclos != null, "la salle du départ, « " + depart + " », n'a pas d'enclos");
            Exiger(poseur.EnclosPose == enclos, "l'enclos posé n'est pas celui de la salle du départ, « " + depart + " »");
            Exiger(poseur.RacineDesMurets != null, "l'enclos de la salle du départ ne pose pas de murets");
            foreach (BordDeLEnclos bord in Enum.GetValues(typeof(BordDeLEnclos)))
                Exiger(poseur.Murets.Any(m => m.bord == bord), "aucun muret n'est posé sur le bord " + bord);
            // Les quatre bords sont à leur hauteur : le haut rendu de chaque tronçon est celui de sa boîte.
            ExigerLesHautsDesMurets(poseur.Murets, MarchandDeLaHalte.SolDe(Retrouver<ControleDeLaSalle>()), false);
            Exiger(poseur.bords != null, "le poseur du décor n'a pas de bords");
            foreach (Transform enfant in poseur.bords)
            {
                if (enfant.GetComponentInChildren<Porte>(true) != null) continue;
                Exiger(!enfant.GetComponentsInChildren<Renderer>(true).Any(r => r.enabled), "le bord " + enfant.name + " montre encore un rendu sous les murets");
            }
            Exiger(poseur.sol != null && enclos.matiereDuSol != null && poseur.sol.sharedMaterial == enclos.matiereDuSol,
                "le sol n'a pas la matière de l'enclos : " + (poseur.sol != null && poseur.sol.sharedMaterial != null ? poseur.sol.sharedMaterial.name : "aucune"));
            Exiger(poseur.Places.Count == poseur.Poses.Count, "le poseur a " + poseur.Places.Count + " place(s) pour " + poseur.Poses.Count + " objet(s) posé(s)");
            Exiger(poseur.Places.Any(p => p.cle == FormesDuDecor.CLE_PIERRE), "aucune pierre dressée n'est posée");
            Exiger(poseur.Places.Any(p => p.cle == FormesDuDecor.CLE_FEU), "aucun feu n'est posé");

            // Le relevé du décor, pour que la dernière photo prouve que rien n'a changé.
            nomsDuReleve = new List<string>();
            releveDuDecor = LeverLeDecor(poseur, nomsDuReleve);

            // Les points qui doivent se voir : les quatre coins du sol, le haut du muret du milieu de chaque bord, la base et le
            // haut de chaque pierre, chaque feu.
            var sol = ScenarioAmbiance.RenduDuSol().bounds;
            var points = new List<(string nom, Vector3 point)>
            {
                ("le coin sud-ouest du sol", new Vector3(sol.min.x, sol.max.y, sol.min.z)),
                ("le coin sud-est du sol", new Vector3(sol.max.x, sol.max.y, sol.min.z)),
                ("le coin nord-ouest du sol", new Vector3(sol.min.x, sol.max.y, sol.max.z)),
                ("le coin nord-est du sol", new Vector3(sol.max.x, sol.max.y, sol.max.z)),
            };
            foreach (BordDeLEnclos bord in Enum.GetValues(typeof(BordDeLEnclos)))
            {
                bool leLongDeX = bord == BordDeLEnclos.Nord || bord == BordDeLEnclos.Sud;
                var duBord = poseur.Murets.Where(m => m.bord == bord).OrderBy(m => leLongDeX ? m.objet.position.x : m.objet.position.z).ToList();
                var milieu = duBord[duBord.Count / 2];
                points.Add(("le haut du muret du milieu du bord " + bord, milieu.objet.position + Vector3.up * milieu.boite.y));
            }
            var gabaritDeLaPierre = poseur.decor.GabaritDe(FormesDuDecor.CLE_PIERRE);
            for (int i = 0; i < poseur.Places.Count; i++)
            {
                var place = poseur.Places[i];
                var objet = poseur.Poses[i];
                if (place.cle == FormesDuDecor.CLE_PIERRE)
                {
                    Exiger(gabaritDeLaPierre != null, "le décor des salles n'a pas de gabarit pour la pierre dressée");
                    points.Add(("la base de la pierre " + i, objet.position));
                    points.Add(("le haut de la pierre " + i, objet.position + Vector3.up * gabaritDeLaPierre.Boite(place.taille).y));
                }
                else if (place.cle == FormesDuDecor.CLE_FEU)
                    points.Add(("le feu " + i, objet.position));
            }

            // La caméra garde sa rotation de jeu et recule depuis le centre du sol, jusqu'à la plus petite distance où tout cela
            // tient dans la photo.
            var centre = new Vector3(sol.center.x, sol.max.y, sol.center.z);
            Reculer(camera, centre, DISTANCE_MINIMALE_M, points, "le sol, ses murets, ses pierres et ses feux");
            positionDuCadreDuDecor = camera.transform.position;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            foreach (var (nom, point) in points)
                Exiger(DansLaPhoto(camera, point, out var vu), nom + " est hors de la photo : " + vu);
        }

        [ScenarioDeCapture("premiere-salle", "a-marques")]
        internal static IEnumerator Marques(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var salle = Retrouver<ControleDeLaSalle>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var bandeau = Retrouver<BandeauDeLArene>();
            Exiger(salle.horloge == horloge, "la salle ne joue pas sur le morceau de la scène");
            Exiger(salle.heros == controle, "la salle ne suit pas le héros");
            Exiger(salle.depart != null, "la salle n'a pas de cercle de départ");

            // La run est débranchée : la salle joue son fichier d'un bout à l'autre, et sa sortie ne recharge pas la scène sous
            // les photos.
            salle.Sortir = () => { };
            salle.AvantDOuvrir = null;
            bandeau.run = null;
            Retrouver<PanneauDesCommandes>().run = null;
            // La caméra reprend le cadre de jeu que « 0-avant-le-cercle » a gardé avant de reculer : l'écart de jeu est le vrai.
            if (cadreDeJeuGarde) camera.transform.SetPositionAndRotation(positionDeJeu, rotationDeJeu);
            ecartDeJeu = camera.transform.position - controle.transform.position;
            hauteurDuHeros = controle.transform.position.y;

            // La première salle de la run, lue par le cœur dans le fichier de la run, puis chargée dans la salle de la scène.
            bool acceptee = salle.Charger(LaPremiereSalleDeLaRun());
            Exiger(acceptee && salle.Refus == null, "la première salle de la run est refusée : " + salle.Refus);
            Exiger(salle.Etat == EtatDeLaSalle.Attente, "la première salle de la run n'attend pas après son chargement : " + salle.Etat);
            Exiger(salle.Donnees != null && salle.Donnees.Vagues.Count >= 1, "la première salle de la run n'a pas de vague");
            var premiere = salle.Donnees.Vagues[0];
            Exiger(premiere.TempsApres >= 0, "la première vague de la première salle de la run n'entre pas par ses temps");
            var pillard = salle.catalogue.Trouver(TYPE_DU_PILLARD);
            Exiger(pillard != null, "le catalogue n'a pas de type " + TYPE_DU_PILLARD);
            Exiger(pillard.tempsDeLaMarque > 0 && pillard.tempsDeLaSortie > 0, "le pillard ne sort pas de la neige : sa marque ou sa sortie n'a pas de durée");
            Exiger(salle.catalogue.matiereDeLaMarque != null, "le catalogue n'a pas de matière de la marque");
            Exiger(salle.catalogue.matiereDeLaMarque != salle.catalogue.matiereDuDanger, "la matière de la marque est celle du danger");
            var nordEst = Entree(salle, ENTREE_NORD_EST);
            var nordOuest = Entree(salle, ENTREE_NORD_OUEST);

            // L'horloge audio est figée : le héros entre dans le cercle au milieu d'un temps, la salle s'ouvre sur le suivant.
            Time.timeScale = 0f;
            source = new SourceAudioFigee { TempsDsp = 1 };
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null));
            Exiger(horloge.Demarrer(source), "le morceau ne part pas");
            horloge.Taire();
            duree = 60.0 / horloge.reglages.tempo;
            controle.Placer(salle.depart.position + Vector3.up * hauteurDuHeros);
            Physics.SyncTransforms();
            camera.transform.position = controle.transform.position + ecartDeJeu;
            Poser(horloge, TEMPS_DE_L_ENTREE + MOITIE);
            yield return null;
            Exiger(salle.Etat == EtatDeLaSalle.Combat, "le héros dans le cercle ne lance pas la salle : " + salle.Etat);
            Exiger(salle.TempsDOuverture == TEMPS_DE_L_ENTREE + 1, "la salle ne s'ouvre pas sur le temps suivant : " + salle.TempsDOuverture);
            Exiger(salle.EnnemisVivants == 0, "des ennemis entrent à l'ouverture");

            // La première vague entre sur son temps, pas avant.
            tempsDeLEntree = salle.TempsDOuverture + premiere.TempsApres;
            Poser(horloge, tempsDeLEntree);
            yield return null;
            Exiger(salle.VaguesParties == 1, "la première vague n'est pas entrée sur son temps : " + salle.VaguesParties + " vague(s)");
            Exiger(salle.EnnemisVivants == premiere.Ennemis.Count, "la première vague n'a pas tous ses ennemis : " + salle.EnnemisVivants + " au lieu de " + premiere.Ennemis.Count);

            // La photo se prend au milieu de la marque.
            Poser(horloge, tempsDeLEntree + pillard.tempsDeLaMarque * MOITIE);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            var pillards = salle.Ennemis.ToList();
            Exiger(pillards.Count == premiere.Ennemis.Count, "la première vague a " + pillards.Count + " pillard(s) au lieu de " + premiere.Ennemis.Count);
            var points = new List<(string nom, Vector3 point)> { ("cercle de départ", salle.depart.position) };
            for (int i = 0; i < pillards.Count; i++)
            {
                var ennemi = pillards[i];
                string nom = "le pillard " + i;
                Exiger(ennemi.reglages.type == TYPE_DU_PILLARD, nom + " est de type " + ennemi.reglages.type + " au lieu de " + TYPE_DU_PILLARD);
                Exiger(ennemi.SortDuSol, nom + " ne sort pas de la neige");
                Exiger(ennemi.Automate.EnMarque, nom + " n'est pas dans le temps de sa marque");
                Exiger(!ennemi.Touchable, nom + " se touche alors qu'il est dans la neige");
                Exiger(ennemi.Marque != null && ennemi.Marque.enabled, nom + " n'a pas sa marque au sol");
                var matiere = ennemi.Marque.sharedMaterial;
                Exiger(matiere == salle.catalogue.matiereDeLaMarque, "la marque de " + nom + " n'a pas la matière de la marque : " + (matiere != null ? matiere.name : "aucune"));
                Exiger(matiere != salle.catalogue.matiereDuDanger, "la marque de " + nom + " a la matière du danger");
                var rendus = ennemi.GetComponentsInChildren<Renderer>(true);
                Exiger(rendus.Length > 0, nom + " n'a aucun rendu : le contrôle ne prouverait rien");
                Exiger(rendus.All(r => !r.enabled), nom + " montre son corps pendant sa marque");
                points.Add((nom + " (sa marque)", ennemi.Marque.transform.position));
            }

            // La caméra garde sa rotation et recule depuis le milieu entre le cercle de départ et les entrées du nord, jusqu'à
            // la plus petite distance où le cercle et toutes les marques tiennent dans la photo.
            var entreesDuNord = (nordEst.position + nordOuest.position) * (float)MOITIE;
            var vise = Vector3.Lerp(salle.depart.position, entreesDuNord, (float)MOITIE);
            Reculer(camera, vise, DISTANCE_MINIMALE_M, points, "le cercle de départ et les marques");
            positionDuCadre = camera.transform.position;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            foreach (var (nom, point) in points)
            {
                Exiger(DansLaPhoto(camera, point, out var vu), nom + " est hors de la photo : " + vu);
            }
        }

        [ScenarioDeCapture("premiere-salle", "b-mi-sortie")]
        internal static IEnumerator MiSortie(Camera camera)
        {
            var salle = Retrouver<ControleDeLaSalle>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            Exiger(source != null && salle.Etat == EtatDeLaSalle.Combat && salle.VaguesParties == 1, "la salle n'est pas restée en combat avec sa première vague");
            var premiere = salle.Donnees.Vagues[0];
            Exiger(salle.EnnemisVivants == premiere.Ennemis.Count, "la première vague n'est pas restée entière : " + salle.EnnemisVivants + " ennemi(s)");
            var pillard = salle.catalogue.Trouver(TYPE_DU_PILLARD);
            // Le sol est celui du cercle de départ : les entrées sont à sa hauteur, et la fabrique pose le milieu du corps d'une
            // demi-hauteur au-dessus du sol de l'entrée.
            float sol = salle.depart.position.y;
            foreach (var entree in salle.entrees)
                Exiger(Mathf.Abs(entree.position.y - sol) < TOLERANCE_ENTRE_PILLARDS_M, "l'entrée " + entree.name + " n'est pas à la hauteur du cercle de départ");
            float hauteurDeLaPlace = sol + pillard.hauteurDuCorps * (float)MOITIE;

            Poser(horloge, tempsDeLEntree + pillard.tempsDeLaMarque + pillard.tempsDeLaSortie * MOITIE);
            camera.transform.position = positionDuCadre;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            var pillards = salle.Ennemis.ToList();
            Exiger(pillards.Count == premiere.Ennemis.Count, "la première vague a " + pillards.Count + " pillard(s) au lieu de " + premiere.Ennemis.Count);
            for (int i = 0; i < pillards.Count; i++)
            {
                var ennemi = pillards[i];
                string nom = "le pillard " + i;
                Exiger(ennemi.SortDuSol, nom + " ne sort plus de la neige");
                Exiger(!ennemi.Automate.EnMarque, nom + " est encore dans le temps de sa marque");
                float part = ennemi.PartDeLaSortie;
                Exiger(part > PART_MINIMALE_DE_LA_SORTIE && part < PART_MAXIMALE_DE_LA_SORTIE,
                    nom + " n'est pas à mi-sortie : " + part.ToString("0.00", CultureInfo.InvariantCulture));
                var rendus = ennemi.GetComponentsInChildren<Renderer>(true);
                Exiger(rendus.Any(r => r.enabled), nom + " ne montre aucun rendu de son corps à mi-sortie");
                Exiger(ennemi.Marque != null && ennemi.Marque.enabled, nom + " n'a plus sa marque au sol");
                float y = ennemi.transform.position.y;
                Exiger(y > hauteurDeLaPlace - pillard.hauteurDuCorps && y < hauteurDeLaPlace,
                    nom + " n'est pas à moitié hors du sol : sa racine est à " + y.ToString("0.00", CultureInfo.InvariantCulture)
                    + " m, entre " + (hauteurDeLaPlace - pillard.hauteurDuCorps).ToString("0.00", CultureInfo.InvariantCulture)
                    + " et " + hauteurDeLaPlace.ToString("0.00", CultureInfo.InvariantCulture));
                Exiger(!ennemi.Touchable, nom + " se touche alors qu'il sort de la neige");
                Exiger(DansLaPhoto(camera, ennemi.transform.position, out var vu), nom + " est hors de la photo : " + vu);
            }
        }

        [ScenarioDeCapture("premiere-salle", "c-a-plusieurs")]
        internal static IEnumerator APlusieurs(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var salle = Retrouver<ControleDeLaSalle>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            Exiger(source != null && salle.Etat == EtatDeLaSalle.Combat && salle.VaguesParties == 1, "la salle n'est pas restée en combat avec sa première vague");
            var pillard = salle.catalogue.Trouver(TYPE_DU_PILLARD);
            Exiger(salle.Donnees.Vagues.Count >= 2, "la première salle de la run n'a pas de deuxième vague");
            var deuxieme = salle.Donnees.Vagues[1];
            Exiger(deuxieme.EnnemisRestants >= 0, "la deuxième vague n'entre pas quand il reste peu d'ennemis : la photo ne montre pas l'enchaînement");
            // Les pillards en vie sont ceux qui restent de la première vague, plus la deuxième.
            int attendus = deuxieme.EnnemisRestants + deuxieme.Ennemis.Count;
            Exiger(attendus > pillard.annoncesEnsemble, "il y a " + attendus + " pillard(s) pour " + pillard.annoncesEnsemble + " annonce(s) ensemble : aucun ne tourne");

            // La première vague a fini de sortir de la neige.
            Poser(horloge, tempsDeLEntree + pillard.tempsDeLaMarque + pillard.tempsDeLaSortie + APRES_LA_SORTIE);
            yield return null;
            Exiger(!salle.Ennemis.Any(e => e.SortDuSol), "un pillard de la première vague sort encore de la neige : sa sortie n'est pas finie");

            // Des pillards de la première vague tombent, un par un, jusqu'à ce que la deuxième entre.
            int vivantsAuDepart = salle.EnnemisVivants;
            for (int i = 0; i < vivantsAuDepart && salle.VaguesParties < 2; i++)
            {
                var cible = salle.Ennemis.FirstOrDefault(e => e.Touchable);
                Exiger(cible != null, "aucun pillard de la première vague ne se touche");
                cible.Encaisser(controle.reglages, cible.Automate.PointsDeVie);
                yield return null;
            }
            Exiger(salle.VaguesParties == 2, "la deuxième vague n'entre pas quand il reste " + salle.EnnemisVivants + " pillard(s)");
            Exiger(salle.EnnemisVivants == attendus, "il y a " + salle.EnnemisVivants + " pillard(s) en vie au lieu de " + attendus);

            // La deuxième vague sort de la neige.
            Poser(horloge, TempsActuel(horloge) + pillard.tempsDeLaMarque + pillard.tempsDeLaSortie + TEMPS_DE_MARGE_APRES_LA_SORTIE);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            Exiger(!salle.Ennemis.Any(e => e.SortDuSol), "un pillard sort encore de la neige : sa sortie n'est pas finie");
            // Une image de plus : chacun, en approche, prend sa place dans la meute.
            yield return null;

            var pillards = salle.Ennemis.ToList();
            Exiger(pillards.Count == attendus, "il y a " + pillards.Count + " pillard(s) en vie au lieu de " + attendus);
            var meute = salle.Meute(TYPE_DU_PILLARD);
            Exiger(meute != null, "les pillards n'ont pas de meute");
            Exiger(meute.Places >= pillards.Count, "la meute n'a que " + meute.Places + " place(s) pour " + pillards.Count + " pillard(s)");
            var herosAuSol = SurLeSol(controle.transform.position);
            var places = new List<int>();
            for (int i = 0; i < pillards.Count; i++)
            {
                int place = meute.PlaceDe(pillards[i].Automate);
                if (place < 0) place = meute.PassageDe(pillards[i].Automate);
                Exiger(place >= 0, "le pillard " + i + " n'a pas de place dans la meute : " + Etats(pillards, meute, herosAuSol));
                places.Add(place);
            }

            // Chacun se pose sur le point de sa place autour du héros. Le temps du jeu étant arrêté, personne n'y marche.
            for (int i = 0; i < pillards.Count; i++)
            {
                var point = meute.Point(places[i], herosAuSol);
                Deplacer(pillards[i], new Vector3(point.x, 0, point.y));
            }
            Physics.SyncTransforms();

            // La caméra de jeu suit le héros ; elle recule d'un pas à la fois tant qu'un pillard ne se voit pas.
            var depart = controle.transform.position + ecartDeJeu;
            camera.transform.position = depart;
            var vus = pillards.Select((e, i) => ("le pillard " + i, e.transform.position)).ToList();
            Reculer(camera, depart, 0f, vus, "les pillards");

            // Juste avant un temps entier, ils décident à leur place : la meute en laisse annoncer deux, les autres tournent.
            Poser(horloge, Math.Floor(TempsActuel(horloge)) + 1 - AVANT_LE_TEMPS);
            yield return null;
            var annoncent = pillards.Where(e => e.Automate.Etat == EtatDeLEnnemi.Annonce).ToList();
            Exiger(annoncent.Count == pillard.annoncesEnsemble,
                annoncent.Count + " pillard(s) annoncent leur coup au lieu de " + pillard.annoncesEnsemble + " : " + Etats(pillards, meute, herosAuSol));

            // La photo se prend au milieu de l'annonce, un quart de temps avant la frappe la plus proche.
            double instant = annoncent.Min(e => e.Automate.Attaque.Frappe) - AVANT_LA_FRAPPE;
            Poser(horloge, instant);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            string etats = Etats(pillards, meute, herosAuSol);
            Exiger(salle.EnnemisVivants == attendus, salle.EnnemisVivants + " pillard(s) en vie au lieu de " + attendus + " : " + etats);
            annoncent = pillards.Where(e => e.Automate.Etat == EtatDeLEnnemi.Annonce).ToList();
            Exiger(annoncent.Count == pillard.annoncesEnsemble, annoncent.Count + " pillard(s) en annonce au lieu de " + pillard.annoncesEnsemble + " : " + etats);
            Exiger(pillards.All(e => e.CoupsResolus == 0), "un coup a frappé pendant la pose : " + etats);
            Exiger(controle.PointsDeVie == controle.reglages.pointsDeVie, "le héros a perdu de la vie pendant la pose");
            Exiger(salle.catalogue.matiereDuDanger != null, "le catalogue n'a pas de matière du danger");
            foreach (var ennemi in annoncent)
            {
                Exiger(ennemi.Zone != null && ennemi.Zone.Visible, "la zone d'un pillard qui annonce ne se voit pas : " + etats);
                Exiger(ennemi.Zone.matiere == salle.catalogue.matiereDuDanger, "la zone d'un pillard qui annonce n'a pas la matière du danger");
            }
            for (int i = 0; i < pillards.Count; i++)
            {
                var ici = SurLeSol(pillards[i].transform.position);
                float portee = Vector2.Distance(ici, herosAuSol);
                Exiger(Mathf.Abs(portee - pillard.porteeDeDeclenchement) <= TOLERANCE_DE_LA_PORTEE_M,
                    "le pillard " + i + " est à " + portee.ToString("0.00", CultureInfo.InvariantCulture) + " m du héros au lieu de " + pillard.porteeDeDeclenchement + " m");
                for (int j = i + 1; j < pillards.Count; j++)
                {
                    float ecart = Vector2.Distance(ici, SurLeSol(pillards[j].transform.position));
                    Exiger(ecart >= pillard.ecartAutourDuHeros - TOLERANCE_ENTRE_PILLARDS_M,
                        "les pillards " + i + " et " + j + " sont à " + ecart.ToString("0.00", CultureInfo.InvariantCulture) + " m l'un de l'autre, moins que " + pillard.ecartAutourDuHeros + " m");
                }
            }
            foreach (var (nom, point) in vus)
            {
                Exiger(DansLaPhoto(camera, point, out var vu), nom + " est hors de la photo : " + vu);
            }
        }

        [ScenarioDeCapture("premiere-salle", "d-porte-ouverte")]
        internal static IEnumerator PorteOuverte(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var salle = Retrouver<ControleDeLaSalle>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var poseur = Retrouver<PoseurDuDecor>();
            Exiger(source != null && salle.Etat == EtatDeLaSalle.Combat, "la salle n'est pas restée en combat : « d-porte-ouverte » se joue après « c-a-plusieurs »");
            Exiger(releveDuDecor != null && nomsDuReleve != null, "« 0-avant-le-cercle » n'a pas relevé le décor : « d-porte-ouverte » se joue après lui");
            Exiger(salle.porte != null, "la salle n'a pas de porte");
            Exiger(salle.reglages.tempsDOuvertureDeLaPorte > 0, "la porte de la salle ne s'efface pas en un temps réglé");

            // Chaque ennemi vivant tombe, temps par temps, vague après vague, jusqu'à ce que la salle soit nettoyée, sa porte
            // ouverte et son effacement fini ; l'horloge figée avance d'un temps à chaque image.
            int bornes = TEMPS_DE_L_OUVERTURE_AU_PLUS + TEMPS_PAR_VAGUE_EN_PLUS * salle.NombreDeVagues + salle.reglages.tempsDOuvertureDeLaPorte;
            double temps = Math.Floor(TempsActuel(horloge));
            for (int tour = 0; !(salle.Etat == EtatDeLaSalle.Nettoyee && salle.porte.Ouverte && !salle.porte.EnEffacement); tour++)
            {
                Exiger(tour < bornes, "la salle n'est pas nettoyée, sa porte ouverte et effacée, après " + bornes + " temps : " + salle.Etat + ", "
                    + salle.EnnemisVivants + " ennemi(s), " + salle.VaguesParties + " vague(s) sur " + salle.NombreDeVagues);
                Exiger(!controle.Tombe, "le héros est tombé pendant que la salle se nettoie");
                foreach (var ennemi in salle.Ennemis.ToList())
                    ennemi.Encaisser(controle.reglages, ennemi.reglages.pointsDeVie);
                temps += 1;
                Poser(horloge, temps);
                yield return null;
            }
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            Exiger(salle.Etat == EtatDeLaSalle.Nettoyee, "la salle n'est pas nettoyée : " + salle.Etat);
            Exiger(salle.porte.Ouverte && !salle.porte.EnEffacement, "la porte de la salle n'est pas ouverte, son effacement fini");
            Exiger(salle.EnnemisVivants == 0, "il reste " + salle.EnnemisVivants + " ennemi(s) en vie");
            // La salle ne propose qu'une porte quand la run est débranchée : elle n'ouvre que la première.
            Exiger(salle.secondePorte == null || !salle.secondePorte.Ouverte, "la seconde porte est ouverte alors que la salle n'en ouvre qu'une");

            // La porte est dans le muret du nord, au-delà du centre du sol, et aucun muret ne mord sur elle.
            var porte = salle.porte.transform;
            var sol = ScenarioAmbiance.RenduDuSol().bounds;
            Exiger(porte.position.z > sol.center.z, "la porte n'est pas dans le muret du nord : son z est " + Metres(porte.position.z) + " m, le centre du sol est à " + Metres(sol.center.z) + " m");
            Exiger(PoseurDuDecor.BoiteDuCorps(porte, out var boiteDeLaPorte), "la porte n'a ni boîte de collision ni maillage : son emprise est inconnue");
            for (int i = 0; i < poseur.Murets.Count; i++)
            {
                var muret = poseur.Murets[i];
                Exiger(!MordSur(muret, boiteDeLaPorte), "le muret " + i + " du bord " + muret.bord + " mord sur la porte");
            }

            // Le décor n'a pas changé depuis « 0-avant-le-cercle » : le même relevé, objet par objet, aucun détruit.
            var maintenant = LeverLeDecor(poseur, new List<string>());
            int communs = Math.Min(releveDuDecor.Count, maintenant.Count);
            for (int i = 0; i < communs; i++)
            {
                Exiger(releveDuDecor[i] != null, nomsDuReleve[i] + " est détruit depuis « 0-avant-le-cercle »");
                Exiger(ReferenceEquals(releveDuDecor[i], maintenant[i]), nomsDuReleve[i] + " n'est plus le même objet qu'avant le cercle");
            }
            Exiger(releveDuDecor.Count == maintenant.Count,
                "le décor relevé compte " + maintenant.Count + " objet(s) au lieu de " + releveDuDecor.Count + " avant le cercle");

            // La caméra reprend le cadre de la photo « 0-avant-le-cercle » : les deux photos se comparent à l'œil.
            camera.transform.SetPositionAndRotation(positionDuCadreDuDecor, rotationDeJeu);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
            Exiger(DansLaPhoto(camera, porte.position, out var vu), "la porte est hors de la photo : " + vu);
        }

        [ScenarioDeCapture("premiere-salle", "e-le-long-du-muret-sud")]
        internal static IEnumerator LeLongDuMuretSud(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var salle = Retrouver<ControleDeLaSalle>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var poseur = Retrouver<PoseurDuDecor>();
            Exiger(source != null, "l'horloge figée manque : « e-le-long-du-muret-sud » se joue après « d-porte-ouverte »");
            Exiger(salle.catalogue != null, "la salle n'a pas de catalogue des ennemis");
            var pillard = salle.catalogue.Trouver(TYPE_DU_PILLARD);
            Exiger(pillard != null, "le catalogue n'a pas de type " + TYPE_DU_PILLARD);
            Exiger(salle.catalogue.matiereDuDanger != null, "le catalogue n'a pas de matière du danger");

            // Le décor est celui de la salle du départ, enclos et murets posés : sinon il est reposé, et gardé quelle que soit
            // la run.
            Exiger(poseur.decor != null, "le poseur du décor n'a pas de décor des salles");
            string depart = poseur.decor.salleDuDepart;
            Exiger(!string.IsNullOrEmpty(depart), "le décor des salles ne nomme pas la salle du départ");
            if (poseur.SalleEnCours != depart || poseur.EnclosPose == null || poseur.RacineDesMurets == null)
            {
                poseur.SalleImposee = depart;
                poseur.Poser(depart);
            }
            Exiger(poseur.SalleEnCours == depart && poseur.EnclosPose != null && poseur.RacineDesMurets != null,
                "le décor de la salle du départ, « " + depart + " », n'a pas d'enclos ni de murets");
            var duSud = poseur.Murets.Where(m => m.bord == BordDeLEnclos.Sud).ToList();
            Exiger(duSud.Count > 0, "aucun tronçon de muret n'est posé sur le bord sud : la photo ne prouverait rien");
            var corpsSud = poseur.bords != null ? poseur.bords.Find(NOM_DU_CORPS_SUD) : null;
            Exiger(corpsSud != null, "le poseur du décor n'a pas de bord « " + NOM_DU_CORPS_SUD + " »");
            Exiger(PoseurDuDecor.BoiteDuCorps(corpsSud, out var boiteDuSud), "le bord « " + NOM_DU_CORPS_SUD + " » n'a ni boîte de collision ni maillage");

            // Brandr se tient à `DISTANCE_AU_BORD_SUD_M` de la face intérieure du bord sud, près du milieu ; la caméra de jeu le
            // suit à son écart habituel.
            float niveauDuSol = MarchandDeLaHalte.SolDe(salle);
            var place = new Vector3(boiteDuSud.center.x, controle.transform.position.y, boiteDuSud.max.z + DISTANCE_AU_BORD_SUD_M);
            controle.Placer(place);
            Physics.SyncTransforms();
            camera.transform.SetPositionAndRotation(controle.transform.position + ecartDeJeu, rotationDeJeu);

            // Deux pillards armés, de part et d'autre du héros, à une part de leur portée de déclenchement : ils frappent sans
            // approcher, et leur zone couvre le héros.
            float ecart = pillard.porteeDeDeclenchement * PART_DE_LA_PORTEE_DES_PILLARDS;
            var pillards = new List<ControleDeLEnnemi>();
            foreach (float cote in new[] { -1f, 1f })
            {
                var auSol = new Vector3(place.x + cote * ecart, niveauDuSol, place.z);
                var ennemi = salle.catalogue.Fabriquer(pillard, auSol, controle, horloge, Vector3.right * -cote);
                ennemi.Automate.Eveiller();
                pillards.Add(ennemi);
            }
            Physics.SyncTransforms();
            var vieDuHeros = controle.PointsDeVie;

            // Juste avant un temps entier, ils décident : chacun annonce son coup, sans que le temps du jeu avance.
            Poser(horloge, Math.Floor(TempsActuel(horloge)) + 1 - AVANT_LE_TEMPS);
            yield return null;
            Exiger(pillards.All(e => e.Automate.Etat == EtatDeLEnnemi.Annonce),
                "les deux pillards n'annoncent pas leur coup : " + string.Join(", ", pillards.Select(e => e.Automate.Etat.ToString())));

            // La photo se prend au milieu de l'annonce, un quart de temps avant la frappe la plus proche.
            Poser(horloge, pillards.Min(e => e.Automate.Attaque.Frappe) - AVANT_LA_FRAPPE);
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            Exiger(pillards.All(e => e.Automate.Etat == EtatDeLEnnemi.Annonce && e.CoupsResolus == 0), "un pillard n'est plus en annonce, ou son coup a frappé pendant la pose");
            Exiger(controle.PointsDeVie == vieDuHeros, "le héros a perdu de la vie pendant la pose");
            foreach (var ennemi in pillards)
            {
                Exiger(ennemi.Zone != null && ennemi.Zone.Visible, "la zone d'un pillard qui annonce ne se voit pas");
                Exiger(ennemi.Zone.matiere == salle.catalogue.matiereDuDanger, "la zone d'un pillard qui annonce n'a pas la matière du danger");
            }

            // Les pillards restent sur le sol jouable : entre les extrémités du sol, et en deçà de la face intérieure du sud.
            var sol = ScenarioAmbiance.RenduDuSol().bounds;
            foreach (var ennemi in pillards)
            {
                var ici = ennemi.transform.position;
                float rayon = ennemi.reglages.rayonDuCorps;
                Exiger(ici.x - rayon >= sol.min.x && ici.x + rayon <= sol.max.x && ici.z - rayon >= boiteDuSud.max.z && ici.z + rayon <= sol.max.z,
                    "un pillard sort du sol jouable : il est en x " + Metres(ici.x) + ", z " + Metres(ici.z));
            }

            // Le héros se voit, les pillards aussi.
            var vus = new List<(string nom, Vector3 point)> { ("Brandr", controle.transform.position) };
            for (int i = 0; i < pillards.Count; i++)
                vus.Add(("le pillard " + i, pillards[i].transform.position));
            foreach (var (nom, point) in vus)
                Exiger(DansLaPhoto(camera, point, out var vu), nom + " est hors de la photo : " + vu);

            // Aucun muret ne passe entre la caméra et le centre de Brandr.
            var centre = controle.transform.TransformPoint(controle.Corps.center);
            var versLeHeros = centre - camera.transform.position;
            float longueur = versLeHeros.magnitude;
            var rayon3d = new Ray(camera.transform.position, versLeHeros / longueur);
            for (int i = 0; i < poseur.Murets.Count; i++)
            {
                var muret = poseur.Murets[i];
                if (!HabilleurStudio.Bornes(muret.objet.gameObject, out var bornes)) continue;
                Exiger(!(bornes.IntersectRay(rayon3d, out float distance) && distance < longueur),
                    "le muret " + i + " du bord " + muret.bord + " passe entre la caméra et Brandr : il le cache à " + Metres(distance) + " m de la caméra");
            }

            // Les tronçons du bord sud ont le haut de leur boîte, sans la dépasser.
            ExigerLesHautsDesMurets(duSud, niveauDuSol, true);
        }

        // Chaque tronçon de `troncons` a un haut rendu (le haut de ses rendus, au-dessus de `niveauDuSol`) à
        // `TOLERANCE_DU_HAUT_DU_MURET_M` près de la hauteur de sa boîte ; `sansDepasser`, il ne la dépasse pas de plus de
        // `DEPASSEMENT_DU_HAUT_DU_MURET_M`.
        static void ExigerLesHautsDesMurets(IEnumerable<TronconDeMuret> troncons, float niveauDuSol, bool sansDepasser)
        {
            foreach (var muret in troncons)
            {
                Exiger(HabilleurStudio.Bornes(muret.objet.gameObject, out var bornes), "le tronçon " + muret.objet.name + " du bord " + muret.bord + " n'a aucun rendu");
                float haut = bornes.max.y - niveauDuSol;
                string dit = "le tronçon " + muret.objet.name + " du bord " + muret.bord + " a un haut rendu à " + Metres(haut)
                    + " m, sa boîte dit " + Metres(muret.boite.y) + " m";
                Exiger(Mathf.Abs(haut - muret.boite.y) <= TOLERANCE_DU_HAUT_DU_MURET_M, dit + " : l'écart dépasse " + TOLERANCE_DU_HAUT_DU_MURET_M.ToString("0.00", CultureInfo.InvariantCulture) + " m");
                Exiger(!sansDepasser || haut <= muret.boite.y + DEPASSEMENT_DU_HAUT_DU_MURET_M, dit + " : il monte au-dessus de sa boîte");
            }
        }

        // Le relevé du décor posé : la racine des places, celle des murets, chaque objet posé, chaque objet de muret, et la
        // matière du sol. `noms` reçoit le nom de chaque objet relevé, dans le même ordre.
        static List<Object> LeverLeDecor(PoseurDuDecor poseur, List<string> noms)
        {
            var releve = new List<Object>();
            void Noter(Object objet, string nom)
            {
                releve.Add(objet);
                noms.Add(nom);
            }
            Noter(poseur.Racine, "la racine des places");
            Noter(poseur.RacineDesMurets, "la racine des murets");
            for (int i = 0; i < poseur.Poses.Count; i++)
                Noter(poseur.Poses[i], "l'objet posé " + i + " (" + (i < poseur.Places.Count ? poseur.Places[i].cle : "?") + ")");
            for (int i = 0; i < poseur.Murets.Count; i++)
                Noter(poseur.Murets[i].objet, "le muret " + i + " du bord " + poseur.Murets[i].bord);
            Noter(poseur.sol != null ? poseur.sol.sharedMaterial : null, "la matière du sol");
            return releve;
        }

        // Vrai si l'emprise au sol du tronçon recouvre celle de la boîte `boite` de plus que la tolérance, sur x et sur z.
        static bool MordSur(TronconDeMuret muret, Bounds boite)
        {
            var coins = new[] { -1f, 1f }.SelectMany(sx => new[] { -1f, 1f }.Select(sz =>
                muret.objet.TransformPoint(new Vector3(sx * muret.boite.x * (float)MOITIE, 0f, sz * muret.boite.z * (float)MOITIE)))).ToList();
            float recouvrementEnX = Math.Min(coins.Max(c => c.x), boite.max.x) - Math.Max(coins.Min(c => c.x), boite.min.x);
            float recouvrementEnZ = Math.Min(coins.Max(c => c.z), boite.max.z) - Math.Max(coins.Min(c => c.z), boite.min.z);
            return recouvrementEnX > TOLERANCE_DU_RECOUVREMENT_M && recouvrementEnZ > TOLERANCE_DU_RECOUVREMENT_M;
        }

        static string Metres(float valeur) => valeur.ToString("0.00", CultureInfo.InvariantCulture);

        // Le texte de la première salle de la run : celle que la ligne « premiere » du fichier de la run nomme, lue par le
        // cœur, puis chargée depuis son fichier de salle.
        static TextAsset LaPremiereSalleDeLaRun()
        {
            string chemin = System.IO.Path.Combine(Application.dataPath, "Larsen", "Run", "RunDuJeu.txt");
            string nom = Larsen.Coeur.PlanDeRun.LireFichier(chemin).PremiereSalle;
            Exiger(!string.IsNullOrEmpty(nom), "le fichier de la run ne nomme pas de première salle");
            string fichier = DOSSIER_DES_SALLES_DE_LA_RUN + nom + EXTENSION_D_UNE_SALLE;
            var texte = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(fichier);
            Exiger(texte != null, "le fichier de la première salle de la run, " + fichier + ", est introuvable");
            return texte;
        }

        static Transform Entree(ControleDeLaSalle salle, string nom)
        {
            var entree = salle.entrees.FirstOrDefault(e => e != null && e.name == nom);
            Exiger(entree != null, "la salle n'a pas d'entrée " + nom);
            return entree;
        }

        // Le temps du morceau que l'horloge figée lit, en temps entiers et fractions.
        static double TempsActuel(HorlogeDuMorceau horloge) => (source.TempsDsp - horloge.Depart) / duree;

        // Pose l'horloge figée au temps `temps` du morceau.
        static void Poser(HorlogeDuMorceau horloge, double temps) => source.TempsDsp = horloge.Depart + temps * duree;

        // Déplace l'ennemi au sol en `ou`, sans toucher à ce qu'il est : éveillé, il le reste.
        static void Deplacer(ControleDeLEnnemi ennemi, Vector3 ou)
        {
            ennemi.CorpsDeLEnnemi.enabled = false;
            ennemi.transform.position = new Vector3(ou.x, ennemi.transform.position.y, ou.z);
            ennemi.CorpsDeLEnnemi.enabled = true;
        }

        static Vector2 SurLeSol(Vector3 point) => new Vector2(point.x, point.z);

        // L'état de chaque pillard, sa place dans la meute et sa distance au héros : ce que dit une exception quand
        // l'enchaînement ne donne pas l'état voulu.
        static string Etats(IEnumerable<ControleDeLEnnemi> pillards, MeuteDesEnnemis meute, Vector2 herosAuSol) =>
            string.Join(" ; ", pillards.Select((e, i) => "pillard " + i + " : " + e.Automate.Etat + ", place " + meute.PlaceDe(e.Automate)
                + ", passage " + meute.PassageDe(e.Automate) + ", à "
                + Vector2.Distance(SurLeSol(e.transform.position), herosAuSol).ToString("0.00", CultureInfo.InvariantCulture) + " m du héros"));

        // Recule la caméra le long de son axe de visée depuis `origine`, de `distanceMinimale` mètres puis d'un pas à la fois,
        // jusqu'à la plus petite distance où tous les `points` se voient dans la photo. Sa rotation ne change pas. Sans
        // distance qui convienne jusqu'à la maximale, c'est une erreur.
        static void Reculer(Camera camera, Vector3 origine, float distanceMinimale, IReadOnlyCollection<(string nom, Vector3 point)> points, string ceQuiDoitSeVoir)
        {
            for (float distance = distanceMinimale; distance <= DISTANCE_MAXIMALE_M; distance += PAS_DE_RECUL_M)
            {
                camera.transform.position = origine - camera.transform.forward * distance;
                if (points.All(p => DansLaPhoto(camera, p.point, out _))) return;
            }
            throw new InvalidOperationException("aucune distance de " + distanceMinimale + " à " + DISTANCE_MAXIMALE_M + " m ne montre " + ceQuiDoitSeVoir + " dans la photo");
        }

        // Vrai si `point` se voit dans la photo, à sa taille : l'aspect est celui de la photo, pas celui de la fenêtre. Un
        // point au-delà d'un bord, sous l'interface, ou derrière la caméra, ne se voit pas.
        static bool DansLaPhoto(Camera camera, Vector3 point, out Vector2 vu)
        {
            var salle = Retrouver<ControleDeLaSalle>();
            var reglages = salle.reglages;
            var place = ReperesAuBord.Placer(camera, Capture.LARGEUR, Capture.HAUTEUR, point, reglages.tailleDUnRepereAuBord, reglages.margeDesReperesAuBord,
                Interface(salle));
            vu = place.Position;
            return place.Visible;
        }

        // Les rectangles de l'interface du héros de la salle, à la taille de la photo.
        static List<Rect> Interface(ControleDeLaSalle salle)
        {
            var heros = salle.heros;
            return ReperesAuBord.RectanglesDeLInterface(heros.reglages, heros.horloge != null ? heros.horloge.couches : null, salle.ReglagesDuButin, salle.Emplacements, Capture.LARGEUR, Capture.HAUTEUR);
        }

        static void Exiger(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        static T Retrouver<T>() where T : Object
        {
            var trouve = Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
