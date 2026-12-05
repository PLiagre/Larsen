using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using static Larsen.Captures.ScenarioBoss;

namespace Larsen.Captures
{
    // Le sonneur, le boss des Orgues, de son cercle à sa chute (groupe « sonneur » : `-larsenScenario sonneur`), six photos
    // dans l'ordre de leur nom ; ce que l'une laisse dans la scène, la suivante le reprend. La scène, la salle, la run,
    // l'ambiance, le boss, sa barre, le bandeau, les mots, le panneau et l'écran de fin sont ceux du jeu : rien n'est
    // fabriqué à la main, le sonneur est engagé par le cercle « boss » une fois les Orgues choisies par la run. Le fichier du
    // joueur est un fichier neuf, hors du dépôt, que la dernière photo supprime : la run part à la fonderie et aucune
    // sauvegarde n'est écrite ni lue.
    //   - « a-cercle » : avant toute entrée, les Orgues sont choisies par la run, leur morceau joue et le fondu de l'ambiance
    //     est fini, sur l'horloge audio figée. Le cercle du boss est allumé au sol et son mot « boss » se voit au-dessus, sous
    //     la lumière de la salle des Orgues. Le héros est à sa place de départ, le mannequin est encore là. Le fichier du boss
    //     est celui des Orgues.
    //   - « b-battant » : le héros est entré dans le cercle du boss puis remis à sa place, face au sonneur, au nord de l'arène ;
    //     son morceau a remplacé celui des Orgues, la phase du couplet est entrée et un battant est à mi-annonce : sa zone, un
    //     disque de 2,2 m posé 5 m devant le sonneur, sur le héros, est à moitié remplie. La barre montre sa première part
    //     pleine, allumée ; le bandeau dit « Boss ».
    //   - « c-glas » : toujours au couplet, un glas est à mi-annonce : un grand disque centré sur le sonneur, à moitié rempli,
    //     que le héros, à 5 m, n'atteint pas.
    //   - « d-volee » : la part du couplet est vidée, le refrain s'entend (la deuxième part est allumée) et une volée est entre
    //     le départ de son trait et sa frappe : son couloir de 16 m sur 3, que le cadrage borne, est rempli en partie, et le
    //     trait qui court le long se voit. La lumière a la teinte du refrain, son fondu fini.
    //   - « e-chancelle » : un temps après le début d'une mesure du refrain, la part est vidée : le sonneur chancelle et penche
    //     de son angle, aucune zone ne reste, et la deuxième part de la barre s'éteint tant que la section suivante ne s'entend
    //     pas.
    //   - « f-vaincu » : les parts restantes sont vidées une à une, chacune à l'entrée de sa phase, jusqu'à la chute : le
    //     sonneur est tombé et son corps a disparu, l'écran de fin dit « Boss vaincu » sur son panneau, avec la durée du combat
    //     et le meilleur combo, sans la ligne des salles ; le bandeau, la barre, le mot et le panneau des commandes se taisent.
    // Chaque photo du combat (de « b-battant » à « f-vaincu ») échoue si le mannequin se voit, ou le nom au-dessus de lui, si
    // le boss engagé n'est pas le sonneur (son fichier, ses réglages, son morceau), ou si un sujet sort de l'image : le
    // sonneur, le héros, le centre de la zone photographiée. Chaque zone photographiée (« b-battant », « c-glas »,
    // « d-volee ») échoue aussi si elle n'a pas la forme de ses réglages : sa forme, son rayon, sa longueur et sa largeur, son
    // centre à son avancée devant le sonneur vers le héros, son trait. « a-cercle » échoue si le boss choisi n'est pas celui
    // des Orgues, si l'ambiance ou la lumière n'est pas celle des Orgues, si le fondu n'est pas fini, ou si le héros, le cercle
    // ou le mot sort de l'image.
    // L'horloge audio est figée sur une sortie muette et le temps du jeu arrêté : le scénario pose l'instant du morceau à la
    // main, par petits pas d'un huitième de temps, une image chacun, et rend au héros toute sa vie après chaque pas. Le
    // sonneur ne marche pas (sa marche est en secondes de jeu) : il reste à son arrivée. La caméra suit le héros à l'écart où
    // le scénario la pose : elle est centrée sur ce que chaque photo montre, et recule si cela ne tient pas dans l'image.
    // Les outils de l'horloge, du cadrage et des vérifications sont ceux du groupe « boss » (`ScenarioBoss`).
    static class ScenarioSonneur
    {
        const string LIEU_DES_ORGUES = "orgues";
        const string FICHIER_DU_SONNEUR = "BossDesOrgues";
        const string TYPE_DU_SONNEUR = "sonneur";
        const string BATTANT = "battant";
        const string GLAS = "glas";
        const string VOLEE = "volee";
        const int PHASE_DU_COUPLET = 0;
        const int PHASE_DU_REFRAIN = 1;
        // Le plus de temps que l'horloge avance, un par image, avant que le fondu ou le départ du morceau soit déclaré bloqué.
        const int TEMPS_MAX = 64;
        // Les écarts permis entre la zone posée et les réglages : des mètres, et des degrés.
        const float TOLERANCE_DE_LA_FORME_M = 0.01f;
        const float TOLERANCE_DE_L_AXE_DEG = 1f;
        const float TOLERANCE_DE_LA_TEINTE = 1e-3f;
        // Quand ce que la photo montre ne tient pas dans l'image, la caméra recule de ce pas, au plus ce nombre de fois.
        const float PAS_DU_RECUL_M = 1f;
        const int RECULS_MAX = 60;

        // L'ambiance des Orgues, que « a-cercle » charge et que les photos suivantes comparent à celle de la scène.
        static ReglagesDeLAmbiance orgues;
        // Le dossier du fichier du joueur de ces photos ; nul avant « a-cercle » et après « f-vaincu ».
        static string dossierDuJoueur;

        // ----- les scénarios -----

        [ScenarioDeCapture("sonneur", "a-cercle")]
        static IEnumerator Cercle(Camera camera)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            // Le mannequin reste dans la scène : c'est l'entrée du boss qui le retire, avec son nom.
            var s = Retrouver();
            var sa = ScenarioAmbiance.Retrouver();
            VerifierLeCablage(s);
            if (sa.ambiance.run != s.run || sa.ambiance.boss != s.boss || sa.ambiance.horloge != s.horloge)
                throw new InvalidOperationException("l'ambiance ne suit pas l'horloge, la run et le boss de la scène");
            if (!s.run.Preparer()) throw new InvalidOperationException("la run ne peut pas se jouer : " + s.run.Refus);
            if (!s.boss.Preparer()) throw new InvalidOperationException("le boss ne peut pas se jouer : " + s.boss.Refus);
            if (s.boss.Engage || s.run.Partie || s.salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la scène n'est pas au départ : « a-cercle » se joue avant toute entrée");
            var mannequin = UnityEngine.Object.FindFirstObjectByType<Mannequin>(FindObjectsInactive.Include);
            if (mannequin == null || mannequin.Retire || !mannequin.gameObject.activeInHierarchy)
                throw new InvalidOperationException("le mannequin n'est pas dans la scène avant l'entrée du boss : la photo suivante ne prouverait pas qu'il se retire");
            hauteurDuHeros = s.heros.transform.position.y;
            zone = null;

            orgues = AssetDatabase.LoadAssetAtPath<ReglagesDeLAmbiance>(ScenarioOrgues.CHEMIN_DE_L_AMBIANCE);
            if (orgues == null) throw new InvalidOperationException("l'ambiance des Orgues n'est pas à " + ScenarioOrgues.CHEMIN_DE_L_AMBIANCE);
            var fautes = orgues.Fautes();
            if (fautes.Count > 0) throw new InvalidOperationException("l'ambiance des Orgues est incomplète : " + string.Join(" ; ", fautes));
            if (orgues.teintesDesSections == null || orgues.teintesDesSections.Length <= PHASE_DU_REFRAIN)
                throw new InvalidOperationException("l'ambiance des Orgues n'a pas une teinte pour le refrain");
            ScenarioOrgues.orgues = orgues;
            if (sa.ambiance.reglages == orgues) throw new InvalidOperationException("la scène porte déjà l'ambiance des Orgues : elle devait partir de celle de la fonderie");

            // Les Orgues et le sonneur sont gelés hors du build : le fichier de run complet est repris.
            FichiersComplets.Reprendre();
            // Le fichier du joueur est neuf, loin de toute sauvegarde : il n'existe pas, la run part à la fonderie et le
            // changement de lieu, qui s'enregistre, s'écrit dans ce dossier.
            dossierDuJoueur = Path.Combine(Path.GetTempPath(), "larsen-sonneur-" + Guid.NewGuid().ToString("N"));
            string chemin = Path.Combine(dossierDuJoueur, FichierDuJoueur.NOM_DU_FICHIER);
            if (File.Exists(chemin)) throw new InvalidOperationException("le fichier du joueur existe déjà : " + chemin);
            s.run.UtiliserLeFichierDuJoueur(chemin);
            if (s.run.FichierDuJoueurLu || File.Exists(chemin)) throw new InvalidOperationException("le fichier du joueur est lu alors qu'il n'existe pas");
            if (s.run.Lieu == LIEU_DES_ORGUES || s.run.LieuSuivant != LIEU_DES_ORGUES)
                throw new InvalidOperationException("la run ne part pas d'un lieu d'où l'on passe aux Orgues : elle est au lieu « " + s.run.Lieu + " », la borne mène à « " + s.run.LieuSuivant + " »");

            // Le morceau des salles repart sur une horloge audio figée, sans aucune source qui joue : l'horloge ne se recale
            // sur rien, au passage au morceau du boss non plus.
            Time.timeScale = 0f;
            source = new SourceAudioFigee { TempsDsp = 1 };
            s.horloge.FabriqueDesSorties = (rang, audio) => new SortieMuette();
            s.horloge.UtiliserLesPreferences(new PreferencesDuTemps(s.horloge.reglages, null));
            if (!s.horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
            foreach (var image in Attendre(IMAGES_DE_POSE)) yield return null;

            // Les Orgues choisies par la run : leur morceau joue, et l'ambiance part vers la leur.
            if (!s.run.ChangerDeLieu() || s.run.Lieu != LIEU_DES_ORGUES) throw new InvalidOperationException("la run ne passe pas aux Orgues : elle est au lieu « " + s.run.Lieu + " »");
            var place = s.run.PlaceDuLieu;
            if (place == null || place.morceau == null) throw new InvalidOperationException("les Orgues n'ont pas de morceau dans la scène");
            if (s.horloge.ReglagesEnSections != place.morceau) throw new InvalidOperationException("le morceau des Orgues ne joue pas après le changement de lieu");
            foreach (var image in Attendre(IMAGES_DE_POSE)) yield return null;
            if (sa.ambiance.reglages != orgues) throw new InvalidOperationException("l'ambiance de la scène ne prend pas celle des Orgues après le changement de lieu");

            // Le fondu se finit sur l'horloge audio : un temps par image, jusqu'au départ du morceau et à la fin du fondu.
            double duree = 60.0 / s.horloge.Horloge.Carte.Tempo;
            for (int temps = 0; !(sa.ambiance.PartDuFondu == 1f && s.horloge.Commence); temps++)
            {
                if (temps > TEMPS_MAX) throw new InvalidOperationException("le fondu vers les Orgues n'est pas fini après " + TEMPS_MAX + " temps : " + sa.ambiance.PartDuFondu + ", morceau commencé : " + s.horloge.Commence);
                Poser(s, Instant(s) + duree);
                yield return null;
            }

            // L'image montre le héros, le cercle du boss et son mot.
            var cercleDuBoss = s.boss.cercle.position;
            var points = new List<Vector3>();
            points.AddRange(PointsDuHeros(s));
            points.AddRange(PointsDUnCercle(cercleDuBoss, s.salle.reglages.rayonDuDepart));
            var pointDuMot = cercleDuBoss + Vector3.up * s.mots.reglages.hauteurDesMots;
            points.Add(pointDuMot);
            CadrerEnReculant(camera, points);
            foreach (var image in Attendre(IMAGES_DE_POSE)) yield return null;

            if (s.boss.Engage) throw new InvalidOperationException("le boss est engagé avant que le héros entre dans son cercle");
            if (s.boss.Fichier == null || s.boss.Fichier.name != FICHIER_DU_SONNEUR)
                throw new InvalidOperationException("le boss choisi est celui du fichier « " + (s.boss.Fichier != null ? s.boss.Fichier.name : "aucun") + " » au lieu de « " + FICHIER_DU_SONNEUR + " »");
            if (!s.boss.CercleOuvert) throw new InvalidOperationException("le cercle du boss n'est pas ouvert : il ne se voit pas");
            if (s.boss.RenduDuCercle == null || !s.boss.RenduDuCercle.enabled) throw new InvalidOperationException("le cercle du boss n'est pas allumé");
            ScenarioOrgues.VerifierLesOrgues(sa, AmbianceDeLArene.Lieu.Salle);
            if (mannequin.Retire || !mannequin.gameObject.activeInHierarchy) throw new InvalidOperationException("le mannequin est retiré avant l'entrée du boss");
            // Le mot se lit sur l'écran de la photo : pendant le scénario, la caméra n'a pas encore la cible de la photo.
            s.mots.Actualiser(Capture.LARGEUR, Capture.HAUTEUR);
            if (s.mots.MotDuBoss != MotsDesPortes.MOT_DU_BOSS)
                throw new InvalidOperationException("le mot du boss dit « " + s.mots.MotDuBoss + " » au lieu de « " + MotsDesPortes.MOT_DU_BOSS + " »");
            if (s.mots.Toile == null || !s.mots.Toile.enabled) throw new InvalidOperationException("la toile des mots est éteinte : le mot du boss ne se voit pas");
            VerifierQueCelaSeVoit(camera, "le héros", s.heros.transform.position);
            VerifierQueCelaSeVoit(camera, "le cercle du boss", cercleDuBoss);
            VerifierQueCelaSeVoit(camera, "le mot du boss", pointDuMot);
        }

        [ScenarioDeCapture("sonneur", "b-battant")]
        static IEnumerator Battant(Camera camera)
        {
            var s = Retrouver();
            if (source == null || orgues == null || s.boss.Engage || !s.boss.CercleOuvert)
                throw new InvalidOperationException("« a-cercle » n'a pas laissé le cercle du boss ouvert, l'horloge figée : « b-battant » se joue après lui");

            // Le héros entre dans le cercle du boss : le combat s'engage, le morceau du sonneur part sur la même horloge figée.
            var cercle = s.boss.cercle.position;
            s.heros.Placer(new Vector3(cercle.x, hauteurDuHeros, cercle.z));
            Physics.SyncTransforms();
            for (int i = 0; i < IMAGES_POUR_ENTRER && !s.boss.Engage; i++) yield return null;
            if (!s.boss.Engage) throw new InvalidOperationException("le héros dans le cercle du boss ne l'engage pas");
            if (s.boss.Morceau == null || s.horloge.ReglagesEnSections != s.boss.Morceau) throw new InvalidOperationException("le morceau du sonneur ne remplace pas celui des Orgues");

            // Puis il revient à sa place, face au sonneur, qui reste à son arrivée : le temps du jeu est arrêté.
            var arrivee = s.boss.arrivee.position;
            s.heros.Placer(new Vector3(arrivee.x, hauteurDuHeros, arrivee.z - DISTANCE_DU_HEROS_M));
            Physics.SyncTransforms();
            Poser(s, 0);
            CadrerEnReculant(camera, PointsDuBossEtDuHeros(s));
            foreach (var image in AttendreLaPremierePhase(s)) yield return null;
            if (s.boss.Combat.Phase != PHASE_DU_COUPLET) throw new InvalidOperationException("le sonneur est en phase " + s.boss.Combat.Phase + " au lieu de " + PHASE_DU_COUPLET);

            foreach (var image in TrouverLaMiAnnonce(s, BATTANT, false)) yield return null;
            CadrerEnReculant(camera, PointsDuBossEtDuHeros(s).Concat(PointsDeLaZone(s, zone)).ToList());
            foreach (var image in Attendre(IMAGES_DE_POSE)) yield return null;

            VerifierQueLeBossEstLeSonneur(s);
            VerifierLaZone(s, camera, PHASE_DU_COUPLET, BATTANT, false);
            VerifierLaBarre(s, PHASE_DU_COUPLET);
            VerifierLeBandeau(s);
            VerifierQueLeMannequinEstRetire();
            VerifierQueCelaSeVoit(camera, "le sonneur", s.boss.Corps.transform.position);
            VerifierQueCelaSeVoit(camera, "le héros", s.heros.transform.position);
        }

        [ScenarioDeCapture("sonneur", "c-glas")]
        static IEnumerator Glas(Camera camera)
        {
            var s = Retrouver();
            if (source == null || s.boss.Combat == null || s.boss.Combat.Phase != PHASE_DU_COUPLET)
                throw new InvalidOperationException("« b-battant » n'a pas laissé le couplet en cours : « c-glas » se joue après lui");

            foreach (var image in TrouverLaMiAnnonce(s, GLAS, false)) yield return null;
            CadrerEnReculant(camera, PointsDuBossEtDuHeros(s).Concat(PointsDeLaZone(s, zone)).ToList());
            foreach (var image in Attendre(IMAGES_DE_POSE)) yield return null;

            VerifierQueLeBossEstLeSonneur(s);
            VerifierLaZone(s, camera, PHASE_DU_COUPLET, GLAS, false);
            VerifierLaBarre(s, PHASE_DU_COUPLET);
            VerifierLeBandeau(s);
            VerifierQueLeMannequinEstRetire();
            VerifierQueCelaSeVoit(camera, "le sonneur", s.boss.Corps.transform.position);
            VerifierQueCelaSeVoit(camera, "le héros", s.heros.transform.position);
        }

        [ScenarioDeCapture("sonneur", "d-volee")]
        static IEnumerator Volee(Camera camera)
        {
            var s = Retrouver();
            if (source == null || s.boss.Combat == null || s.boss.Combat.Phase != PHASE_DU_COUPLET)
                throw new InvalidOperationException("« c-glas » n'a pas laissé le couplet en cours : « d-volee » se joue après lui");

            foreach (var image in ViderLaPartEtAllerALaSection(s, PHASE_DU_REFRAIN)) yield return null;
            // Une volée est un tir : entre le départ de son trait et sa frappe, le trait se voit. À la moitié exacte de son
            // annonce, il n'est pas encore parti : la photo se prend entre son départ et sa frappe. Le fondu vers la teinte du
            // refrain, compté sur l'horloge audio, a fini bien avant.
            foreach (var image in TrouverLaMiAnnonce(s, VOLEE, true)) yield return null;
            CadrerEnReculant(camera, PointsDuBossEtDuHeros(s).Concat(PointsDeLaZone(s, zone)).ToList());
            foreach (var image in Attendre(IMAGES_DE_POSE)) yield return null;

            VerifierQueLeBossEstLeSonneur(s);
            VerifierLaZone(s, camera, PHASE_DU_REFRAIN, VOLEE, true);
            VerifierLaTeinte(ScenarioAmbiance.Retrouver(), PHASE_DU_REFRAIN);
            VerifierLaBarre(s, PHASE_DU_REFRAIN);
            VerifierLeBandeau(s);
            VerifierQueLeMannequinEstRetire();
            VerifierQueCelaSeVoit(camera, "le sonneur", s.boss.Corps.transform.position);
            VerifierQueCelaSeVoit(camera, "le héros", s.heros.transform.position);
        }

        [ScenarioDeCapture("sonneur", "e-chancelle")]
        static IEnumerator Chancelle(Camera camera)
        {
            var s = Retrouver();
            if (source == null || s.boss.Combat == null || s.boss.Combat.Phase != PHASE_DU_REFRAIN)
                throw new InvalidOperationException("« d-volee » n'a pas laissé le refrain en cours : « e-chancelle » se joue après lui");

            // Un temps après le début d'une mesure : la section suivante ne s'entend qu'à la mesure d'après, bien plus loin que
            // le chancellement.
            int parMesure = s.horloge.ReglagesEnSections.tempsParMesure;
            for (int pas = 0; !(TempsEnCours(s) >= 0 && TempsEnCours(s) % parMesure == 1); pas++)
            {
                if (pas > PAS_MAX) throw new InvalidOperationException("le morceau n'atteint pas le deuxième temps d'une mesure");
                foreach (var image in Avancer(s, Instant(s) + Pas(s))) yield return null;
            }
            ViderLaPart(s);
            if (!s.boss.Combat.Chancelle) throw new InvalidOperationException("la part vidée ne fait pas chanceler le sonneur");
            yield return null;
            // Le corps penche en `tempsDeLInclinaison` temps : l'horloge avance de ce temps, d'un pas de plus, sans atteindre
            // la section suivante.
            double unTemps = 60.0 / s.horloge.Horloge.Carte.Tempo;
            double avance = s.boss.Reglages.tempsDeLInclinaison * unTemps + Pas(s);
            foreach (var image in Avancer(s, Instant(s) + avance)) yield return null;
            foreach (var image in Attendre(IMAGES_DE_POSE)) yield return null;

            if (!s.boss.Combat.Chancelle) throw new InvalidOperationException("le sonneur ne chancelle plus : la section suivante s'entend déjà");
            if (s.boss.Combat.Phase != PHASE_DU_REFRAIN) throw new InvalidOperationException("le sonneur est passé à la phase " + s.boss.Combat.Phase + " pendant le chancellement");
            var changement = s.horloge.PlanDesSections.Changements.Last();
            if (s.horloge.EchantillonsJoues >= changement.Echantillon) throw new InvalidOperationException("l'horloge a atteint le changement de section : le sonneur ne chancelle plus pour la photo");
            VerifierQueLeBossEstLeSonneur(s);
            float angle = s.boss.Reglages.inclinaisonDuChancellement;
            if (Mathf.Abs(s.boss.Inclinaison - angle) > TOLERANCE_DE_L_ANGLE)
                throw new InvalidOperationException("le sonneur penche de " + s.boss.Inclinaison + " degrés au lieu de " + angle);
            if (s.boss.Zones.Count != 0) throw new InvalidOperationException("il reste " + s.boss.Zones.Count + " zone(s) pendant le chancellement");
            s.barre.Actualiser();
            if (s.barre.Allumee(PHASE_DU_REFRAIN)) throw new InvalidOperationException("la part du refrain est encore allumée pendant le chancellement");
            if (!s.barre.Visible) throw new InvalidOperationException("la barre du boss ne se voit pas pendant le chancellement");
            VerifierLeBandeau(s);
            VerifierQueLeMannequinEstRetire();
            CadrerEnReculant(camera, PointsDuBossEtDuHeros(s));
            foreach (var image in Attendre(IMAGES_DE_POSE)) yield return null;
            VerifierQueCelaSeVoit(camera, "le sonneur", s.boss.Corps.transform.position);
            VerifierQueCelaSeVoit(camera, "le héros", s.heros.transform.position);
        }

        [ScenarioDeCapture("sonneur", "f-vaincu")]
        static IEnumerator Vaincu(Camera camera)
        {
            try
            {
                var s = Retrouver();
                if (source == null || s.boss.Combat == null || !s.boss.Combat.Chancelle || s.boss.Combat.Phase != PHASE_DU_REFRAIN)
                    throw new InvalidOperationException("« e-chancelle » n'a pas laissé le sonneur chancelant au refrain : « f-vaincu » se joue après lui");
                if (s.fin.Ouvert) throw new InvalidOperationException("l'écran de fin est ouvert avant la chute du sonneur");

                // Chaque part restante est vidée à l'entrée de sa phase : le pont, puis le final. Le temps du jeu reste arrêté :
                // l'écran de fin se joue en temps non mis à l'échelle.
                foreach (var image in VersLaSectionSuivante(s, 2)) yield return null;
                foreach (var image in ViderLaPartEtAllerALaSection(s, 3)) yield return null;
                if (s.fin.Ouvert) throw new InvalidOperationException("l'écran de fin est ouvert avant la chute du sonneur");
                ViderLaPart(s);
                if (!s.boss.Vaincu) throw new InvalidOperationException("la part du final vidée, le sonneur ne tombe pas");
                foreach (var image in Attendre(IMAGES_DE_POSE + IMAGES_DE_POSE)) yield return null;
                s.fin.Actualiser();
                s.bandeau.Actualiser();
                s.barre.Actualiser();
                s.panneau.Actualiser();

                VerifierQueLeBossEstLeSonneur(s);
                if (!s.fin.Ouvert) throw new InvalidOperationException("le sonneur tombé, l'écran de fin ne s'ouvre pas");
                if (!s.fin.AuBoss) throw new InvalidOperationException("l'écran de fin ne s'ouvre pas en mode boss");
                if (s.fin.Titre == null || s.fin.Titre.text != EcranDeFin.TITRE_DU_BOSS)
                    throw new InvalidOperationException("le titre de l'écran de fin est « " + (s.fin.Titre != null ? s.fin.Titre.text : "aucun") + " » au lieu de « " + EcranDeFin.TITRE_DU_BOSS + " »");
                if (s.fin.Salles.gameObject.activeSelf) throw new InvalidOperationException("la ligne des salles se voit pour le boss vaincu : « " + s.fin.Salles.text + " »");
                if (string.IsNullOrEmpty(s.fin.Duree.text) || !Regex.IsMatch(s.fin.Duree.text, @"^Durée : \d+ min \d\d s$") || s.fin.SecondesJouees <= 0)
                    throw new InvalidOperationException("l'écran de fin ne dit pas la durée du combat : « " + s.fin.Duree.text + " »");
                if (!Regex.IsMatch(s.fin.Meilleur.text, @"^Meilleur combo : \d+$")) throw new InvalidOperationException("l'écran de fin ne dit pas un meilleur combo : « " + s.fin.Meilleur.text + " »");
                if (s.fin.Toile == null || !s.fin.Toile.enabled || !s.fin.Toile.gameObject.activeInHierarchy) throw new InvalidOperationException("la toile de l'écran de fin n'est pas à l'écran");
                if (s.boss.Corps != null && s.boss.Corps.Visible) throw new InvalidOperationException("le corps du sonneur se voit encore, le sonneur tombé");
                if (s.bandeau.Visible) throw new InvalidOperationException("le bandeau parle sous l'écran de fin : « " + s.bandeau.Phrase + " »");
                if (s.barre.Visible) throw new InvalidOperationException("la barre du boss se voit sous l'écran de fin");
                if (s.panneau.Visible || s.panneau.RappelVisible) throw new InvalidOperationException("le panneau des commandes se voit sous l'écran de fin");
                if (s.mots.MotDuBoss.Length != 0) throw new InvalidOperationException("le mot du boss se voit sous l'écran de fin");
                VerifierQueLeMannequinEstRetire();
            }
            finally
            {
                // Le fichier du joueur n'est pas celui de la machine : il ne survit pas à la dernière photo, ni à un échec.
                NettoyerLeFichierDuJoueur();
            }
        }

        // ----- ce que les photos vérifient -----

        // Le boss du combat est le sonneur : son fichier est celui des Orgues, ses réglages sont les siens, son morceau joue,
        // et son corps est fabriqué de ses réglages.
        static void VerifierQueLeBossEstLeSonneur(Scene s)
        {
            if (s.boss.Combat == null) throw new InvalidOperationException("aucun combat de boss n'est engagé");
            var fichier = s.boss.Fichier;
            if (fichier == null || fichier.name != FICHIER_DU_SONNEUR)
                throw new InvalidOperationException("le boss engagé est celui du fichier « " + (fichier != null ? fichier.name : "aucun") + " » au lieu de « " + FICHIER_DU_SONNEUR + " »");
            var reglages = s.boss.Reglages;
            if (reglages == null || reglages.type != TYPE_DU_SONNEUR)
                throw new InvalidOperationException("le boss engagé est de type « " + (reglages != null ? reglages.type : "aucun") + " » au lieu de « " + TYPE_DU_SONNEUR + " »");
            if (s.boss.Morceau == null || s.horloge.ReglagesEnSections != s.boss.Morceau) throw new InvalidOperationException("le morceau qui joue n'est pas celui du sonneur");
            if (s.boss.Corps == null || s.boss.Corps.reglages != reglages) throw new InvalidOperationException("le corps du boss n'est pas fabriqué des réglages du sonneur");
        }

        // La zone photographiée est celle de l'attaque `nom`, dans la phase `phase`, et a la forme de ses réglages : sa forme,
        // son rayon (un disque), sa longueur et sa largeur (un couloir), son centre à son avancée devant le sonneur vers le
        // héros (le sonneur lui-même si l'avancée est nulle). Un tir montre son trait ; un coup qui n'en est pas un est à
        // moitié rempli. Son centre est dans l'image.
        static void VerifierLaZone(Scene s, Camera camera, int phase, string nom, bool tir)
        {
            if (s.boss.Combat.Phase != phase) throw new InvalidOperationException("le sonneur est en phase " + s.boss.Combat.Phase + " au lieu de " + phase);
            if (zone == null) throw new InvalidOperationException("aucune zone n'est posée");
            if (!s.boss.Zones.Contains(zone)) throw new InvalidOperationException("la zone « " + zone.Nom + " » n'est plus posée");
            if (zone.Nom != nom) throw new InvalidOperationException("la zone photographiée est « " + zone.Nom + " » au lieu de « " + nom + " »");
            if (!zone.Visible) throw new InvalidOperationException("la zone « " + nom + " » ne se voit pas");
            if (!s.boss.Reglages.Attaque(nom, out var forme)) throw new InvalidOperationException("les réglages du sonneur ne dessinent pas « " + nom + " »");
            var a = zone.Attaque;
            if (a.Forme != forme.formeDeLaZone) throw new InvalidOperationException("la zone « " + nom + " » est un " + a.Forme + " au lieu d'un " + forme.formeDeLaZone);
            if (a.Forme == FormeDeLaZone.Disque)
            {
                if (Mathf.Abs(a.Rayon - forme.rayonDeLaZone) > TOLERANCE_DE_LA_FORME_M)
                    throw new InvalidOperationException("le disque « " + nom + " » a un rayon de " + a.Rayon + " m au lieu de " + forme.rayonDeLaZone + " m");
            }
            else
            {
                if (Mathf.Abs(a.Longueur - forme.longueurDeLaZone) > TOLERANCE_DE_LA_FORME_M)
                    throw new InvalidOperationException("le couloir « " + nom + " » est long de " + a.Longueur + " m au lieu de " + forme.longueurDeLaZone + " m");
                if (Mathf.Abs(a.DemiLargeur * 2 - forme.largeurDeLaZone) > TOLERANCE_DE_LA_FORME_M)
                    throw new InvalidOperationException("le couloir « " + nom + " » est large de " + a.DemiLargeur * 2 + " m au lieu de " + forme.largeurDeLaZone + " m");
            }
            if (tir && !(forme.avanceDuDepart > 0)) throw new InvalidOperationException("les réglages de « " + nom + " » ne la font pas partir en avance : ce n'est pas un tir");
            if (a.EstUnTir != tir)
                throw new InvalidOperationException("la zone « " + nom + " » " + (tir ? "n'est pas un tir : son trait ne part pas avant sa frappe" : "est un tir : ce coup part en frappant"));

            // Le centre est à l'avancée devant le sonneur, vers le héros ; un couloir part de là, tourné vers le héros.
            var lui3 = s.boss.Corps.transform.position;
            var lui = new Vector2(lui3.x, lui3.z);
            var ici3 = s.heros.transform.position;
            var versLeHeros = new Vector2(ici3.x, ici3.z) - lui;
            float avancee = Vector2.Distance(a.Centre, lui);
            if (Mathf.Abs(avancee - forme.avanceeDeLaZone) > TOLERANCE_DE_LA_FORME_M)
                throw new InvalidOperationException("la zone « " + nom + " » est à " + avancee + " m du sonneur au lieu de son avancée, " + forme.avanceeDeLaZone + " m");
            if (forme.avanceeDeLaZone > 0 && Vector2.Angle(a.Centre - lui, versLeHeros) > TOLERANCE_DE_L_AXE_DEG)
                throw new InvalidOperationException("la zone « " + nom + " » n'est pas posée devant le sonneur, vers le héros");
            if (a.Forme == FormeDeLaZone.Couloir && Vector2.Angle(a.Direction, versLeHeros) > TOLERANCE_DE_L_AXE_DEG)
                throw new InvalidOperationException("le couloir « " + nom + " » n'est pas tourné vers le héros");

            if (tir)
            {
                if (!zone.TraitVisible) throw new InvalidOperationException("le trait de la zone « " + nom + " » ne se voit pas");
                var trait = zone.RenduDuTrait;
                if (trait == null || !trait.enabled) throw new InvalidOperationException("le rendu du trait de la zone « " + nom + " » est éteint");
                if (zone.AvanceeDuTrait > LONGUEUR_CADREE_M) throw new InvalidOperationException("le trait de la zone « " + nom + " » est hors de la part cadrée du couloir");
                if (!(zone.PartRemplie > 0 && zone.PartRemplie < 1)) throw new InvalidOperationException("la zone « " + nom + " » est remplie à " + zone.PartRemplie + " au lieu d'une part entre son début et sa frappe");
                VerifierQueCelaSeVoit(camera, "le trait de la zone « " + nom + " »", trait.transform.position);
            }
            else if (Mathf.Abs(zone.PartRemplie - MILIEU_DE_L_ANNONCE) > TOLERANCE_DE_LA_PART)
            {
                throw new InvalidOperationException("la zone « " + nom + " » est remplie à " + zone.PartRemplie + " au lieu de la moitié");
            }
            VerifierQueCelaSeVoit(camera, "la zone « " + nom + " »", new Vector3(a.Centre.x, s.boss.arrivee.position.y, a.Centre.y));
        }

        // Au boss : la section entendue est `section`, le fondu est fini et la lumière a la teinte de cette section des Orgues.
        static void VerifierLaTeinte(ScenarioAmbiance.Scene s, int section)
        {
            if (s.ambiance.reglages != orgues) throw new InvalidOperationException("l'ambiance lue n'est pas celle des Orgues");
            if (s.ambiance.LieuEnCours != AmbianceDeLArene.Lieu.Boss) throw new InvalidOperationException("l'ambiance est celle du lieu « " + s.ambiance.LieuEnCours + " » au lieu du boss");
            if (s.ambiance.Section != section) throw new InvalidOperationException("l'ambiance est à la section " + s.ambiance.Section + " au lieu de " + section);
            long entendue = s.horloge.PlanDesSections.SectionEntendue(s.horloge.EchantillonsJoues);
            if (entendue != section) throw new InvalidOperationException("le morceau fait entendre la section " + entendue + " au lieu de " + section);
            if (s.ambiance.PartDuFondu != 1f) throw new InvalidOperationException("le fondu n'est pas fini : " + s.ambiance.PartDuFondu);
            var attendue = orgues.teintesDesSections[section];
            var vue = s.ambiance.lumiere.color;
            if (Mathf.Abs(vue.r - attendue.r) > TOLERANCE_DE_LA_TEINTE || Mathf.Abs(vue.g - attendue.g) > TOLERANCE_DE_LA_TEINTE
                || Mathf.Abs(vue.b - attendue.b) > TOLERANCE_DE_LA_TEINTE || Mathf.Abs(vue.a - attendue.a) > TOLERANCE_DE_LA_TEINTE)
                throw new InvalidOperationException("la lumière est " + vue + " au lieu de la teinte " + attendue + " de la section " + section + " des Orgues");
        }

        // ----- le cadrage -----

        // Centre les points, puis, s'ils ne tiennent pas dans l'image, recule la caméra le long de sa visée et les centre de
        // nouveau, jusqu'à ce qu'ils tiennent ; passé `RECULS_MAX` reculs, la vérification de la photo dit ce qui sort.
        static void CadrerEnReculant(Camera camera, List<Vector3> points)
        {
            for (int recul = 0; ; recul++)
            {
                Cadrer(camera, points);
                if (points.All(p => SeVoitDansLImage(camera, p)) || recul >= RECULS_MAX) return;
                camera.transform.position -= camera.transform.forward * PAS_DU_RECUL_M;
            }
        }

        static void NettoyerLeFichierDuJoueur()
        {
            if (dossierDuJoueur != null && Directory.Exists(dossierDuJoueur)) Directory.Delete(dossierDuJoueur, true);
            dossierDuJoueur = null;
        }
    }
}
