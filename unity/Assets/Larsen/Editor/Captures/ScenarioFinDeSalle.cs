using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace Larsen.Captures
{
    // La fin d'une salle nettoyée par le dernier coup du héros (groupe « fin-de-salle » : `-larsenScenario fin-de-salle`),
    // trois photos dans l'ordre de leur nom ; ce que l'une laisse dans la scène, la suivante le reprend. La scène, la run, la
    // salle, le seuil, le butin et la caméra sont ceux du jeu : la run n'est pas débranchée, la première salle de la run est
    // celle des pillards, et c'est la run qui pose l'objet sur le seuil à l'image du nettoyage. Rien n'est fabriqué à la main.
    //   - « a-dernier-coup » : la run part du cercle, et chaque pillard qui entre tombe d'un coup qui lui retire toute sa vie,
    //     l'horloge avançant d'un temps par image, jusqu'à ce qu'il n'en reste qu'un, toutes les vagues parties et sorti de la
    //     neige. Il est posé devant le héros, à une part de la portée de son attaque, et sa vie est ramenée sous les dégâts de
    //     ce coup, sans l'abattre. Le temps du jeu repasse alors à 1, l'horloge audio restant figée (aucun ennemi ne frappe,
    //     leurs coups se lisant sur elle) : le héros presse l'attaque, et son coup abat le pillard. À l'image où la salle est
    //     nettoyée, le ralenti de la fin de salle est en cours et le temps du jeu est sous 1. L'horloge est ensuite avancée de
    //     la moitié de la durée du ralenti, au plus fort de sa tenue : le temps du jeu est au facteur du ralenti, et l'écart de
    //     la caméra au héros est plus court que celui que la caméra de jeu tenait depuis le cercle. La photo est celle de la
    //     caméra de jeu approchée, que le scénario ne déplace pas : le héros, au milieu de son coup, et l'objet qui monte.
    //   - « b-objet-mi-sortie » : le ralenti est levé (comme le ferait un dash du joueur), parce que la caméra du ralenti
    //     serait reposée à chaque image, et la moitié de la sortie de l'objet est tombée : l'horloge est posée à l'instant du
    //     nettoyage plus la moitié des temps que la sortie dure. L'objet du seuil est à mi-hauteur hors de la neige. La caméra
    //     recule le long de son axe depuis un point entre le seuil et la porte : l'objet se voit sur la photo.
    //   - « c-salle-rendue » : l'horloge est posée à une mesure après le nettoyage, au-delà du ralenti, de la sortie de l'objet
    //     et de l'effacement de la porte. Le temps du jeu est entier, plus aucun ralenti ne court, la caméra est à sa place de
    //     jeu (le héros plus l'écart noté en « a ») et la lit comme son nouvel écart, la porte est ouverte, et l'objet est
    //     sorti, à sa hauteur du seuil. La caméra ne recule que si la porte et l'objet ne tiennent pas dans la photo ; la
    //     photo montre la salle rendue.
    // L'horloge audio est figée sur une sortie muette : la marque, la sortie, les vagues, la sortie de l'objet et l'effacement
    // de la porte, qui ne lisent que l'horloge audio, ne dépendent pas de la cadence de la capture. Le temps du jeu est arrêté
    // tant que les vagues tombent, entier le temps du coup (le ralenti ne part que lui entier), puis ralenti par le jeu.
    static class ScenarioFinDeSalle
    {
        const int IMAGES_DE_POSE = 10;
        // Les images qu'un état attend pour être lu : la caméra, le seuil et le ralenti se relisent à chaque image.
        const int IMAGES_D_ATTENTE = 5;
        // Les images qu'un coup du héros a pour abattre le dernier pillard, avant que le scénario échoue.
        const int IMAGES_DU_COUP_AU_PLUS = 120;
        // Les vagues d'une salle partent au plus tard ce nombre de temps après son ouverture ; chaque vague en laisse quatre de
        // plus avant que le nettoyage soit déclaré en retard.
        const int TEMPS_DE_L_OUVERTURE_AU_PLUS = 64;
        const int TEMPS_PAR_VAGUE_EN_PLUS = 4;
        // La salle des pillards : le type du catalogue de la première salle de la run.
        const string TYPE_DU_PILLARD = "contact";
        // Le dernier pillard est posé à cette part de la portée du coup du héros, devant lui.
        const float PART_DE_LA_PORTEE = 0.6f;
        // Ce qui lui reste de vie, en part des dégâts du coup : de quoi tomber du coup, sans que le jugement du temps compte.
        const float PART_DE_VIE_QUI_RESTE = 0.5f;
        // Le milieu d'une durée.
        const double MOITIE = 0.5;
        // L'objet du seuil à mi-sortie : sa part de la sortie tient dans cette plage.
        const float PART_MINIMALE_DE_LA_SORTIE = 0.4f;
        const float PART_MAXIMALE_DE_LA_SORTIE = 0.6f;
        // La caméra recule le long de son axe de visée, vers le seuil : à cette distance, la porte ouverte et l'objet tiennent
        // au milieu de l'image.
        const float DISTANCE_DU_SEUIL_M = 14f;
        // Pour montrer la salle rendue, la caméra de jeu recule d'un pas à la fois, jusqu'à ce que la porte et l'objet se voient.
        const float DISTANCE_MAXIMALE_M = 60f;
        const float PAS_DE_RECUL_M = 1f;
        // La salle rendue : l'horloge est posée à une mesure de temps après le nettoyage.
        const int TEMPS_DE_LA_MESURE = 4;
        // L'écart toléré entre deux positions, deux écarts de caméra, deux facteurs de temps.
        const float TOLERANCE = 1e-3f;
        // L'écart toléré entre deux instants de l'horloge, en secondes : celui des arrondis d'un double.
        const double TOLERANCE_DE_L_HORLOGE_S = 1e-6;

        // Ce que « a-dernier-coup » laisse, et que les suivants reprennent.
        static bool nettoyee;
        static bool ralentiLeve;
        // L'instant de l'horloge figée à l'image du nettoyage.
        static double instantDuNettoyage;
        // L'écart de la caméra de jeu au héros, noté depuis le cercle avant le dernier coup.
        static Vector3 ecartNote;
        static ControleDeLEnnemi dernier;

        [ScenarioDeCapture("fin-de-salle", "a-dernier-coup")]
        static IEnumerator DernierCoup(Camera camera)
        {
            nettoyee = false;
            ralentiLeve = false;
            foreach (var image in ScenarioRun.DemarrerLaRun(camera)) yield return null;
            var s = ScenarioRun.Retrouver();
            var source = ScenarioRun.source;
            var reglages = s.salle.reglages;
            var suiveuse = CameraDeJeu(camera, s);

            // La caméra de jeu, depuis le cercle : l'écart qu'elle tient au héros est celui de la scène.
            for (int i = 0; i < IMAGES_D_ATTENTE; i++) yield return null;
            ecartNote = suiveuse.Ecart;
            Exiger(ecartNote.magnitude > 0, "la caméra de jeu ne tient aucun écart au héros");
            Exiger(Vector3.Distance(ecartNote, ScenarioRun.ecartDeJeu) <= TOLERANCE, "la caméra de jeu tient l'écart " + ecartNote + " au lieu de celui de la scène, " + ScenarioRun.ecartDeJeu);
            Exiger(!s.salle.Fin.EnCours && Time.timeScale == 0f, "un ralenti court, ou le temps du jeu n'est pas arrêté, avant la salle");

            // Les vagues tombent, temps du jeu arrêté, jusqu'à ce qu'il ne reste qu'un pillard, toutes les vagues parties.
            double duree = 60.0 / s.horloge.reglages.tempo;
            double temps = Math.Floor((source.TempsDsp - s.horloge.Depart) / duree);
            int bornes = TEMPS_DE_L_OUVERTURE_AU_PLUS + TEMPS_PAR_VAGUE_EN_PLUS * s.salle.NombreDeVagues;
            dernier = null;
            for (int tour = 0; dernier == null; tour++)
            {
                Exiger(tour < bornes, "il reste plus d'un pillard après " + bornes + " temps : " + s.salle.EnnemisVivants + " ennemi(s), " + s.salle.VaguesParties + " vague(s) sur " + s.salle.NombreDeVagues);
                Exiger(!s.heros.Tombe, "le héros est tombé avant le dernier coup");
                Exiger(s.salle.Etat == EtatDeLaSalle.Combat, "la salle est nettoyée avant le dernier coup du héros : " + s.salle.Etat);
                var vivants = s.salle.Ennemis.ToList();
                bool toutesParties = s.salle.VaguesParties == s.salle.NombreDeVagues;
                if (toutesParties && vivants.Count == 1 && vivants[0].Touchable)
                {
                    dernier = vivants[0];
                    break;
                }
                // Toutes les vagues parties, un seul pillard est gardé, le premier qui est sorti de la neige.
                var garde = toutesParties ? vivants.FirstOrDefault(e => e.Touchable) : null;
                foreach (var ennemi in vivants)
                    if (ennemi != garde) ennemi.Encaisser(s.heros.reglages, ennemi.Automate.PointsDeVie);
                temps += 1;
                source.TempsDsp = s.horloge.Depart + temps * duree;
                yield return null;
            }
            Exiger(dernier.reglages.type == TYPE_DU_PILLARD, "le dernier ennemi est de type " + dernier.reglages.type + " au lieu de " + TYPE_DU_PILLARD);
            Exiger(!dernier.SortDuSol, "le dernier pillard sort encore de la neige");

            // Devant le héros, à la portée de son coup, la vie ramenée sous les dégâts de ce coup.
            float degats = s.heros.DegatsDe(ActionDuHeros.Attaque);
            float portee = s.heros.Automate.Arme.portee;
            Exiger(degats > 0 && portee > 0, "le coup du héros n'a ni dégâts ni portée : " + degats + " pour " + portee + " m");
            var versLaDroite = Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized;
            Deplacer(dernier, s.heros.transform.position + versLaDroite * (portee * PART_DE_LA_PORTEE));
            var versLePillard = new Vector2(versLaDroite.x, versLaDroite.z);
            float aRetirer = dernier.Automate.PointsDeVie - degats * PART_DE_VIE_QUI_RESTE;
            if (aRetirer > 0) dernier.Encaisser(s.heros.reglages, aRetirer);
            float vie = dernier.Automate.PointsDeVie;
            Exiger(vie > 0 && vie <= degats, "le dernier pillard a " + vie + " point(s) de vie : le coup de " + degats + " ne le ferait pas tomber, ou il est déjà tombé");
            Exiger(s.salle.Etat == EtatDeLaSalle.Combat && s.salle.EnnemisVivants == 1, "la salle n'a pas gardé son dernier pillard : " + s.salle.Etat);

            // Le temps du jeu est entier, l'horloge audio figée : le héros presse l'attaque, et son coup est le dernier.
            Time.timeScale = 1f;
            Exiger(s.heros.Commander(ActionDuHeros.Attaque, versLePillard), "l'attaque du héros ne part pas");
            for (int image = 0; s.salle.Etat != EtatDeLaSalle.Nettoyee; image++)
            {
                Exiger(image < IMAGES_DU_COUP_AU_PLUS, "le coup du héros n'abat pas le dernier pillard après " + IMAGES_DU_COUP_AU_PLUS + " images : il a " + dernier.Automate.PointsDeVie
                    + " point(s) de vie, à " + Distance(s.heros, dernier) + " m du héros, état du héros " + s.heros.Automate.Etat + ", état du pillard " + dernier.Automate.Etat);
                Exiger(!s.heros.Tombe, "le héros est tombé pendant le dernier coup");
                yield return null;
            }
            Exiger(dernier.Automate.Etat == EtatDeLEnnemi.Tombe && s.heros.Automate.ADejaTouche(dernier), "la salle est nettoyée sans que le coup du héros ait abattu le dernier pillard");
            instantDuNettoyage = source.TempsDsp;

            // À l'image du nettoyage : le ralenti court, le temps du jeu est sous 1.
            Exiger(s.salle.Fin.EnCours, "la salle nettoyée par le dernier coup ne lance pas le ralenti de la fin de salle");
            Exiger(Time.timeScale < 1f, "le temps du jeu vaut " + Time.timeScale.ToString("0.###", CultureInfo.InvariantCulture) + " à l'image du nettoyage : il n'est pas ralenti");
            nettoyee = true;

            // La moitié du ralenti passée sur l'horloge audio : il est au plus fort de sa tenue, le facteur posé et la caméra approchée.
            source.TempsDsp = instantDuNettoyage + reglages.DureeDuRalenti * MOITIE;
            for (int i = 0; i < IMAGES_D_ATTENTE; i++) yield return null;
            Exiger(s.salle.Fin.EnCours, "le ralenti ne tient plus à la moitié de sa durée");
            float facteur = reglages.FacteurDuRalenti;
            Exiger(Mathf.Abs(Time.timeScale - facteur) <= TOLERANCE, "le temps du jeu vaut " + Time.timeScale.ToString("0.###", CultureInfo.InvariantCulture) + " au milieu du ralenti au lieu de " + facteur.ToString("0.###", CultureInfo.InvariantCulture));
            float avant = ecartNote.magnitude;
            float pendant = suiveuse.Ecart.magnitude;
            Exiger(pendant < avant * (1f - TOLERANCE), "la caméra ne s'approche pas : son écart au héros est de " + pendant.ToString("0.###", CultureInfo.InvariantCulture) + " m, contre " + avant.ToString("0.###", CultureInfo.InvariantCulture) + " m avant");
        }

        [ScenarioDeCapture("fin-de-salle", "b-objet-mi-sortie")]
        static IEnumerator ObjetMiSortie(Camera camera)
        {
            var s = ScenarioRun.Retrouver();
            var source = ScenarioRun.source;
            var reglages = s.salle.reglages;
            Exiger(nettoyee && s.salle.Etat == EtatDeLaSalle.Nettoyee && s.salle.Fin.EnCours, "« a-dernier-coup » n'a pas laissé la salle nettoyée en plein ralenti : « b-objet-mi-sortie » se joue après lui");
            var suiveuse = CameraDeJeu(camera, s);
            Exiger(s.seuil.Pose && s.seuil.AuSol != null, "la salle nettoyée ne pose aucun objet sur le seuil");

            // Le ralenti serait reposé à chaque image sur la caméra de jeu : il est levé, comme un dash du joueur le lèverait, et
            // la caméra retrouve son écart.
            s.salle.Fin.Lever();
            for (int i = 0; i < IMAGES_D_ATTENTE; i++) yield return null;
            ralentiLeve = true;
            Exiger(!s.salle.Fin.EnCours && Time.timeScale == 1f, "le ralenti levé laisse le temps du jeu à " + Time.timeScale.ToString("0.###", CultureInfo.InvariantCulture));
            Exiger(Vector3.Distance(suiveuse.Ecart, ecartNote) <= TOLERANCE, "la caméra ne retrouve pas son écart de jeu après le ralenti : " + suiveuse.Ecart + " au lieu de " + ecartNote);

            // La moitié de la sortie : un demi-temps du morceau, pour des temps à tempo constant.
            int tempsDeLaSortie = reglages.TempsDApparitionDeLaRecompense;
            Exiger(tempsDeLaSortie > 0, "la sortie de l'objet du seuil n'a pas de durée");
            double dureeDeLaSortie = tempsDeLaSortie * 60.0 / s.horloge.reglages.tempo;
            double milieu = instantDuNettoyage + dureeDeLaSortie * MOITIE;
            Exiger(milieu >= source.TempsDsp - TOLERANCE_DE_L_HORLOGE_S,"le milieu de la sortie de l'objet tombe avant le milieu du ralenti, que « a-dernier-coup » a déjà passé : la part de la sortie ne recule pas");
            source.TempsDsp = milieu;
            for (int i = 0; i < IMAGES_DE_POSE; i++) yield return null;

            var seuil = s.seuil;
            float part = seuil.PartDeLaSortie;
            Exiger(part >= PART_MINIMALE_DE_LA_SORTIE && part <= PART_MAXIMALE_DE_LA_SORTIE, "l'objet du seuil n'est pas à mi-sortie : sa part de la sortie est " + part.ToString("0.00", CultureInfo.InvariantCulture));
            Exiger(seuil.FormeVisible, "la forme de l'objet du seuil ne se voit pas à mi-sortie");
            float bas = seuil.Seuil.y - seuil.reglages.tailleDeLObjet * (float)MOITIE;
            float haut = seuil.Seuil.y + seuil.reglages.hauteurDeLObjet;
            float y = seuil.Forme.transform.position.y;
            Exiger(y > bas && y < haut, "l'objet du seuil n'est pas à mi-hauteur : son centre est à " + y.ToString("0.00", CultureInfo.InvariantCulture) + " m, entre " + bas.ToString("0.00", CultureInfo.InvariantCulture) + " et " + haut.ToString("0.00", CultureInfo.InvariantCulture));

            // La caméra garde sa rotation et recule le long de son axe, depuis un point entre le seuil et la porte.
            var porte = s.salle.porte;
            var seconde = s.salle.secondePorte != null ? s.salle.secondePorte : porte;
            var entreLesPortes = (porte.transform.position + seconde.transform.position) * (float)MOITIE;
            var porteAuSol = new Vector3(entreLesPortes.x, seuil.Seuil.y, entreLesPortes.z);
            camera.transform.position = Vector3.Lerp(seuil.Seuil, porteAuSol, (float)MOITIE) - camera.transform.forward * DISTANCE_DU_SEUIL_M;
            for (int i = 0; i < IMAGES_DE_POSE; i++) yield return null;

            ScenarioRun.VerifierQueCelaSeVoit(camera, s, "l'objet du seuil", seuil.Forme.transform.position);
            Exiger(seuil.PartDeLaSortie >= PART_MINIMALE_DE_LA_SORTIE && seuil.PartDeLaSortie <= PART_MAXIMALE_DE_LA_SORTIE, "l'objet du seuil n'est plus à mi-sortie sur la photo : " + seuil.PartDeLaSortie.ToString("0.00", CultureInfo.InvariantCulture));
        }

        [ScenarioDeCapture("fin-de-salle", "c-salle-rendue")]
        static IEnumerator SalleRendue(Camera camera)
        {
            var s = ScenarioRun.Retrouver();
            var source = ScenarioRun.source;
            var reglages = s.salle.reglages;
            Exiger(nettoyee && ralentiLeve && s.salle.Etat == EtatDeLaSalle.Nettoyee, "« b-objet-mi-sortie » n'a pas laissé la salle nettoyée, le ralenti levé : « c-salle-rendue » se joue après lui");
            var suiveuse = CameraDeJeu(camera, s);

            // Une mesure après le nettoyage, au-delà du ralenti, de la sortie de l'objet et de l'effacement de la porte.
            double duree = 60.0 / s.horloge.reglages.tempo;
            double apres = TEMPS_DE_LA_MESURE * duree;
            double dureeDeLaSortie = reglages.TempsDApparitionDeLaRecompense * duree;
            double dureeDeLaPorte = reglages.tempsDOuvertureDeLaPorte * duree;
            Exiger(apres > Math.Max(reglages.DureeDuRalenti, Math.Max(dureeDeLaSortie, dureeDeLaPorte)), "une mesure ne dépasse pas le ralenti, la sortie de l'objet et l'effacement de la porte");
            source.TempsDsp = instantDuNettoyage + apres;

            // La caméra à sa place de jeu : le héros, plus l'écart noté, plus le tremblement en cours, que la caméra lit hors de
            // son écart.
            PlacerLaCameraDeJeu(camera, s);
            for (int i = 0; i < IMAGES_DE_POSE; i++) yield return null;

            Exiger(Mathf.Approximately(Time.timeScale, 1f), "le temps du jeu vaut " + Time.timeScale.ToString("0.###", CultureInfo.InvariantCulture) + " dans la salle rendue");
            Exiger(!s.salle.Fin.EnCours, "le ralenti court encore dans la salle rendue");
            Exiger(s.seuil.Pose && s.seuil.PartDeLaSortie == 1f, "l'objet du seuil n'est pas sorti de la neige : sa part de la sortie est " + s.seuil.PartDeLaSortie.ToString("0.00", CultureInfo.InvariantCulture));
            ScenarioRun.VerifierLesPortes(s);
            Exiger(s.salle.porte.Ouverte, "la porte de la salle rendue n'est pas ouverte");
            Exiger(s.seuil.FormeVisible, "la forme de l'objet du seuil ne se voit pas dans la salle rendue");
            var attendu = s.seuil.Seuil + Vector3.up * s.seuil.reglages.hauteurDeLObjet;
            Exiger(Vector3.Distance(s.seuil.Forme.transform.position, attendu) <= TOLERANCE, "l'objet du seuil n'est pas à " + s.seuil.reglages.hauteurDeLObjet.ToString("0.###", CultureInfo.InvariantCulture) + " m du seuil : il est en " + s.seuil.Forme.transform.position + " au lieu de " + attendu);
            Exiger(Vector3.Distance(suiveuse.Ecart, ecartNote) <= TOLERANCE, "l'écart de la caméra est " + suiveuse.Ecart + " au lieu de celui noté, " + ecartNote);

            // La porte et l'objet tiennent dans la photo ; la caméra recule le long de son axe tant que l'un d'eux n'y est pas.
            var points = new List<(string nom, Vector3 point)> { ("la première porte", s.salle.porte.transform.position), ("l'objet du seuil", s.seuil.Forme.transform.position) };
            if (s.run.Run.Portes.Count > 1) points.Add(("la seconde porte", s.salle.secondePorte.transform.position));
            var origine = camera.transform.position;
            float recul = 0f;
            while (!points.All(p => SeVoit(camera, s, p.point)))
            {
                recul += PAS_DE_RECUL_M;
                Exiger(recul <= DISTANCE_MAXIMALE_M, "aucun recul jusqu'à " + DISTANCE_MAXIMALE_M + " m ne montre " + string.Join(", ", points.Select(p => p.nom)) + " dans la photo");
                camera.transform.position = origine - camera.transform.forward * recul;
            }
            for (int i = 0; i < IMAGES_DE_POSE; i++) yield return null;
            foreach (var (nom, point) in points)
                ScenarioRun.VerifierQueCelaSeVoit(camera, s, nom, point);
        }

        // La caméra qui suit le héros : celle de la scène, que le scénario photographie. Sans elle, le ralenti n'a rien à approcher.
        static CameraDuHeros CameraDeJeu(Camera camera, ScenarioRun.Scene s)
        {
            var vue = s.heros.vue;
            var suiveuse = vue != null ? vue.GetComponent<CameraDuHeros>() : null;
            Exiger(suiveuse != null && vue.transform == camera.transform, "la caméra photographiée n'est pas celle que le héros suit : le ralenti ne s'y verrait pas");
            return suiveuse;
        }

        // Pose la caméra à sa place de jeu : le héros plus l'écart noté, plus le tremblement que la caméra a posé à son dernier
        // cadrage, qu'elle relit hors de son écart.
        static void PlacerLaCameraDeJeu(Camera camera, ScenarioRun.Scene s)
        {
            var tremble = s.heros.Tremblement.Decalage;
            camera.transform.position = s.heros.transform.position + ecartNote + camera.transform.right * tremble.x + camera.transform.up * tremble.y;
        }

        // Déplace l'ennemi au sol en `ou`, sans toucher à ce qu'il est : éveillé, il le reste.
        static void Deplacer(ControleDeLEnnemi ennemi, Vector3 ou)
        {
            ennemi.CorpsDeLEnnemi.enabled = false;
            ennemi.transform.position = new Vector3(ou.x, ennemi.transform.position.y, ou.z);
            ennemi.CorpsDeLEnnemi.enabled = true;
            Physics.SyncTransforms();
        }

        // La distance au sol entre le héros et l'ennemi, en mètres, au centième.
        static string Distance(ControleDuHeros heros, ControleDeLEnnemi ennemi)
        {
            var ecart = ennemi.transform.position - heros.transform.position;
            ecart.y = 0;
            return ecart.magnitude.ToString("0.00", CultureInfo.InvariantCulture);
        }

        // Vrai si `point` se voit dans la photo, hors de l'interface : il n'a pas besoin de repère au bord.
        static bool SeVoit(Camera camera, ScenarioRun.Scene s, Vector3 point)
        {
            var heros = s.salle.heros;
            var interfaceDeLEcran = ReperesAuBord.RectanglesDeLInterface(heros.reglages, heros.horloge != null ? heros.horloge.couches : null,
                s.salle.ReglagesDuButin, s.salle.Emplacements, Capture.LARGEUR, Capture.HAUTEUR, s.salle.ReglagesDeLaRun);
            return ReperesAuBord.Placer(camera, Capture.LARGEUR, Capture.HAUTEUR, point, s.salle.reglages.tailleDUnRepereAuBord, s.salle.reglages.margeDesReperesAuBord, interfaceDeLEcran).Visible;
        }

        static void Exiger(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
