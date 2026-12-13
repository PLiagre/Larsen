using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // La première salle de la run, celle des pillards (groupe « premiere-salle » : `-larsenScenario premiere-salle`), trois
    // photos dans l'ordre de leur nom ; ce que l'une pose reste pour la suivante. La salle est celle que nomme la ligne
    // « premiere » du fichier de la run, chargée dans la salle de la scène, la run débranchée, comme le bandeau et le panneau
    // des commandes : la salle se joue seule, et ses vagues entrent par ses entrées, rien n'est fabriqué à la main. Un point
    // se voit s'il tombe dans la photo hors de l'interface.
    //   - « a-marques » : la première vague vient d'entrer, au milieu du temps de sa marque. Les pillards ne sont pas encore
    //     là : à chacune de leurs entrées du nord, une marque de la matière froide de la marque, jamais celle du danger, est
    //     posée sur la neige, et aucun corps ne se voit. La caméra recule depuis le milieu entre le cercle de départ et ces
    //     entrées, assez pour que le cercle et toutes les marques tiennent dans la photo.
    //   - « b-mi-sortie » : le même cadre, à la moitié de la sortie de la neige. Chaque pillard est à moitié hors du sol, sa
    //     marque encore dessous ; il n'est pas encore touchable.
    //   - « c-a-plusieurs » : avec la caméra de jeu, depuis le cercle. Deux pillards de la première vague sont tombés, la
    //     deuxième est sortie de la neige, et quatre pillards sont à leur place sur l'anneau autour du héros, écartés les uns des
    //     autres. Deux annoncent leur coup, leur zone du danger au sol ; les deux autres tournent autour du héros sans annoncer.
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
