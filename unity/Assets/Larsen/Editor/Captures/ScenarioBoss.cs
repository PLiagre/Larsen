using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Larsen.Captures
{
    // Le boss, de son cercle à sa chute (groupe « boss » : `-larsenScenario boss`), sept photos dans l'ordre de leur nom ;
    // ce que l'une laisse dans la scène, la suivante le reprend. La scène, la salle, la run, le boss, sa barre, le bandeau, les
    // mots, le panneau et l'écran de fin sont ceux du jeu : rien n'est fabriqué à la main. Le boss ne peut pas chanceler après
    // son final (vider sa dernière part le fait tomber) : le chancellement se photographie donc à la fin du refrain.
    //   - « a-cercle » : avant toute entrée, le cercle de départ de la salle et, en miroir, le cercle du boss, tous deux au sol,
    //     et le mot « boss » sur son fond plein au-dessus du cercle du boss. Le héros est à sa place de départ, entre eux.
    //   - « b-couplet » : le héros est entré dans le cercle du boss puis remis à sa place, face au boss, au nord de l'arène ;
    //     la phase du couplet est entrée et une frappe est à mi-annonce : sa zone, un disque devant le boss, est à moitié
    //     remplie. La barre du boss montre sa première part pleine, allumée, et trois parts éteintes ; le bandeau dit « Boss ».
    //   - « c-refrain » : la part du couplet est vidée, le refrain s'entend : la deuxième part est allumée, la première éteinte.
    //     Une onde est à mi-annonce : un grand disque centré sur le boss, à moitié rempli.
    //   - « d-chancelle » : un temps après le début d'une mesure du refrain, la part est vidée : le boss chancelle et penche de
    //     son angle, aucune zone ne reste, et la deuxième part de la barre s'éteint tant que la section suivante ne s'entend pas.
    //   - « e-pont » : le pont s'entend (la troisième part est allumée) et une salve est entre le départ de son trait et sa
    //     frappe : son couloir, long de plusieurs mètres, est à demi rempli, et le trait qui court le long se voit.
    //   - « f-final » : la part du pont est vidée, le final s'entend (la dernière part est allumée) et au moins deux zones se
    //     voient ensemble : une annonce commence quand la précédente n'est pas encore frappée.
    //   - « g-vaincu » : la part du final est vidée : le boss est tombé et son corps a disparu, l'écran de fin dit « Boss vaincu »
    //     sur son panneau, avec la durée du combat et le meilleur combo, sans la ligne des salles ; le bandeau, la barre, le
    //     mot et le panneau des commandes se taisent.
    // L'horloge audio est figée sur une sortie muette et le temps du jeu arrêté : le scénario pose l'instant du morceau à la
    // main, par petits pas d'un huitième de temps, une image chacun, et rend au héros toute sa vie après chaque pas. Le boss ne
    // marche pas (sa marche est en secondes de jeu) : il reste à son arrivée. La caméra suit le héros à l'écart où le scénario
    // la pose : elle est centrée sur ce que chaque photo montre (le boss, le héros, les zones).
    static class ScenarioBoss
    {
        const int FREQUENCE = 48000;
        // Le morceau des salles a commencé quand le scénario le pose à cet instant (en secondes) après son départ.
        const double INSTANT_DU_MORCEAU_DES_SALLES_S = 0.5;
        // Les images laissées aux objets de la scène pour se mettre à jour après une pose.
        const int IMAGES_DE_POSE = 6;
        const int IMAGES_POUR_ENTRER = 8;
        // Le pas de l'horloge : une part de temps.
        const int PAS_PAR_TEMPS = 8;
        // Le plus de pas qu'une attente peut durer avant que le scénario la dise bloquée.
        const int PAS_MAX = 400;
        // Un coup du héros qui vide n'importe quelle part d'un seul coup.
        const float COUP_QUI_VIDE = 100000f;
        // Le héros se tient à cette distance du boss, au sud de son arrivée.
        const float DISTANCE_DU_HEROS_M = 5f;
        // L'horloge avance de ce temps dans le chancellement, sans atteindre la section suivante.
        const double AVANCE_DU_CHANCELLEMENT_S = 0.3;
        const float TOLERANCE_DE_L_ANGLE = 0.5f;
        const float TOLERANCE_DE_LA_PART = 0.05f;
        const float MILIEU_DE_L_ANNONCE = 0.5f;
        // Ce qu'un couloir compte pour le cadrage : sa longueur, au plus ; le reste sort de l'image.
        const float LONGUEUR_CADREE_M = 9f;
        // Les tours que le cadrage se donne pour centrer ses points ; la perspective demande plus d'un tour.
        const int TOURS_DE_CADRAGE = 5;
        // Les marges d'un sujet dans l'image, en parts de sa taille : le bas laisse la place de la barre du boss.
        const float MARGE_DES_COTES = 0.03f;
        const float MARGE_DU_BAS = 0.10f;
        const float MARGE_DU_HAUT = 0.05f;

        sealed class SourceAudioFigee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        // Une sortie qui ne joue rien : l'horloge figée ne se recale sur aucune source, au passage au morceau du boss non plus.
        sealed class SortieMuette : ISortieDuMorceau
        {
            public long Position => 0;
            public bool Joue => false;
            public void Programmer(AudioClip clip, double depart) { }
            public void Arreter() { }
        }

        // Ce que la scène porte et que les scénarios lisent.
        sealed class Scene
        {
            public ControleDuHeros heros;
            public ControleDeLaSalle salle;
            public ControleDeLaRun run;
            public HorlogeDuMorceau horloge;
            public ControleDuBoss boss;
            public BarreDuBoss barre;
            public BandeauDeLArene bandeau;
            public MotsDesPortes mots;
            public PanneauDesCommandes panneau;
            public EcranDeFin fin;
            public EcranDeMort mort;
        }

        static SourceAudioFigee source;
        static float hauteurDuHeros;
        // La zone que le dernier scénario a trouvée à mi-annonce.
        static ZoneDuBoss zone;

        // ----- les scénarios -----

        [ScenarioDeCapture("boss", "a-cercle")]
        static IEnumerator Cercle(Camera camera)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            // Le héros se tient à `DISTANCE_DU_HEROS_M` au sud de l'arrivée du boss, là où la scène pose le mannequin : il le
            // cacherait sur les photos.
            var mannequin = UnityEngine.Object.FindFirstObjectByType<Mannequin>();
            if (mannequin != null) mannequin.gameObject.SetActive(false);
            var s = Retrouver();
            VerifierLeCablage(s);
            if (!s.run.Preparer()) throw new InvalidOperationException("la run ne peut pas se jouer : " + s.run.Refus);
            if (!s.boss.Preparer()) throw new InvalidOperationException("le boss ne peut pas se jouer : " + s.boss.Refus);
            if (s.boss.Engage || s.run.Partie || s.salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la scène n'est pas au départ : « a-cercle » se joue avant toute entrée");
            hauteurDuHeros = s.heros.transform.position.y;

            // Le morceau des salles repart sur une horloge audio figée, sans aucune source qui joue : l'horloge ne se recale
            // sur rien, au passage au morceau du boss non plus.
            Time.timeScale = 0f;
            source = new SourceAudioFigee { TempsDsp = 1 };
            s.horloge.FabriqueDesSorties = (rang, audio) => new SortieMuette();
            s.horloge.UtiliserLesPreferences(new PreferencesDuTemps(s.horloge.reglages, null));
            if (!s.horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
            source.TempsDsp = s.horloge.Depart + INSTANT_DU_MORCEAU_DES_SALLES_S;

            // L'image montre les deux cercles, le mot du boss et le héros.
            var cercleDuBoss = s.boss.cercle.position;
            var points = new List<Vector3>();
            points.AddRange(PointsDuHeros(s));
            points.AddRange(PointsDUnCercle(s.salle.depart.position, s.salle.reglages.rayonDuDepart));
            points.AddRange(PointsDUnCercle(cercleDuBoss, s.salle.reglages.rayonDuDepart));
            var pointDuMot = cercleDuBoss + Vector3.up * s.mots.reglages.hauteurDesMots;
            points.Add(pointDuMot);
            Cadrer(camera, points);
            foreach (var image in Attendre(IMAGES_DE_POSE)) yield return null;

            if (s.boss.Engage) throw new InvalidOperationException("le boss est engagé avant que le héros entre dans son cercle");
            if (!s.boss.CercleOuvert) throw new InvalidOperationException("le cercle du boss n'est pas ouvert : il ne se voit pas");
            if (s.boss.RenduDuCercle == null || !s.boss.RenduDuCercle.enabled) throw new InvalidOperationException("le cercle du boss n'est pas allumé");
            if (s.salle.Cercle == null || !s.salle.Cercle.enabled) throw new InvalidOperationException("le cercle de départ de la salle n'est pas allumé");
            if (s.mots.MotDuBoss != MotsDesPortes.MOT_DU_BOSS)
                throw new InvalidOperationException("le mot du boss dit « " + s.mots.MotDuBoss + " » au lieu de « " + MotsDesPortes.MOT_DU_BOSS + " »");
            if (s.mots.Toile == null || !s.mots.Toile.enabled) throw new InvalidOperationException("la toile des mots est éteinte : le mot du boss ne se voit pas");
            VerifierQueCelaSeVoit(camera, "le héros", s.heros.transform.position);
            VerifierQueCelaSeVoit(camera, "le cercle de départ", s.salle.depart.position);
            VerifierQueCelaSeVoit(camera, "le cercle du boss", cercleDuBoss);
            VerifierQueCelaSeVoit(camera, "le mot du boss", pointDuMot);
        }

        [ScenarioDeCapture("boss", "b-couplet")]
        static IEnumerator Couplet(Camera camera)
        {
            var s = Retrouver();
            if (source == null) throw new InvalidOperationException("« a-cercle » n'a pas figé l'horloge : « b-couplet » se joue après lui");

            // Le héros entre dans le cercle du boss : le combat s'engage, le morceau du boss part sur la même horloge figée.
            var cercle = s.boss.cercle.position;
            s.heros.Placer(new Vector3(cercle.x, hauteurDuHeros, cercle.z));
            Physics.SyncTransforms();
            for (int i = 0; i < IMAGES_POUR_ENTRER && !s.boss.Engage; i++) yield return null;
            if (!s.boss.Engage) throw new InvalidOperationException("le héros dans le cercle du boss ne l'engage pas");
            if (s.horloge.ReglagesEnSections != s.boss.morceau) throw new InvalidOperationException("le morceau du boss ne remplace pas celui des salles");

            // Puis il revient à sa place, face au boss, qui reste à son arrivée : le temps du jeu est arrêté.
            var arrivee = s.boss.arrivee.position;
            s.heros.Placer(new Vector3(arrivee.x, hauteurDuHeros, arrivee.z - DISTANCE_DU_HEROS_M));
            Physics.SyncTransforms();
            source.TempsDsp = s.horloge.Depart;
            Cadrer(camera, PointsDuBossEtDuHeros(s));
            foreach (var image in AttendreLaPremierePhase(s)) yield return null;
            if (s.boss.Combat.Phase != 0) throw new InvalidOperationException("le boss est en phase " + s.boss.Combat.Phase + " au lieu de 0");

            foreach (var image in TrouverLaMiAnnonce(s, "frappe", false)) yield return null;
            Cadrer(camera, PointsDuBossEtDuHeros(s).Concat(PointsDeLaZone(s, zone)).ToList());
            foreach (var image in Attendre(IMAGES_DE_POSE)) yield return null;

            VerifierLaZone(s, camera, 0, false);
            VerifierLaBarre(s, 0);
            VerifierLeBandeau(s);
            VerifierQueCelaSeVoit(camera, "le boss", s.boss.Corps.transform.position);
            VerifierQueCelaSeVoit(camera, "le héros", s.heros.transform.position);
        }

        [ScenarioDeCapture("boss", "c-refrain")]
        static IEnumerator Refrain(Camera camera)
        {
            var s = Retrouver();
            if (source == null || s.boss.Combat == null || s.boss.Combat.Phase != 0) throw new InvalidOperationException("« b-couplet » n'a pas laissé le couplet en cours : « c-refrain » se joue après lui");

            foreach (var image in ViderLaPartEtAllerALaSection(s, 1)) yield return null;
            foreach (var image in TrouverLaMiAnnonce(s, "onde", false)) yield return null;
            Cadrer(camera, PointsDuBossEtDuHeros(s).Concat(PointsDeLaZone(s, zone)).ToList());
            foreach (var image in Attendre(IMAGES_DE_POSE)) yield return null;

            VerifierLaZone(s, camera, 1, false);
            VerifierLaBarre(s, 1);
            VerifierLeBandeau(s);
            VerifierQueCelaSeVoit(camera, "le boss", s.boss.Corps.transform.position);
            VerifierQueCelaSeVoit(camera, "le héros", s.heros.transform.position);
        }

        [ScenarioDeCapture("boss", "d-chancelle")]
        static IEnumerator Chancelle(Camera camera)
        {
            var s = Retrouver();
            if (source == null || s.boss.Combat == null || s.boss.Combat.Phase != 1) throw new InvalidOperationException("« c-refrain » n'a pas laissé le refrain en cours : « d-chancelle » se joue après lui");

            // Un temps après le début d'une mesure : la section suivante ne s'entend qu'à la mesure d'après, bien plus loin que
            // le chancellement.
            int parMesure = s.horloge.ReglagesEnSections.tempsParMesure;
            for (int pas = 0; !(TempsEnCours(s) >= 0 && TempsEnCours(s) % parMesure == 1); pas++)
            {
                if (pas > PAS_MAX) throw new InvalidOperationException("le morceau n'atteint pas le deuxième temps d'une mesure");
                foreach (var image in Avancer(s, Instant(s) + Pas(s))) yield return null;
            }
            ViderLaPart(s);
            if (!s.boss.Combat.Chancelle) throw new InvalidOperationException("la part vidée ne fait pas chanceler le boss");
            yield return null;
            foreach (var image in Avancer(s, Instant(s) + AVANCE_DU_CHANCELLEMENT_S)) yield return null;
            foreach (var image in Attendre(IMAGES_DE_POSE)) yield return null;

            if (!s.boss.Combat.Chancelle) throw new InvalidOperationException("le boss ne chancelle plus : la section suivante s'entend déjà");
            if (s.boss.Combat.Phase != 1) throw new InvalidOperationException("le boss est passé à la phase " + s.boss.Combat.Phase + " pendant le chancellement");
            var changement = s.horloge.PlanDesSections.Changements.Last();
            if (s.horloge.EchantillonsJoues >= changement.Echantillon) throw new InvalidOperationException("l'horloge a atteint le changement de section : le boss ne chancelle plus pour la photo");
            float angle = s.boss.Reglages.inclinaisonDuChancellement;
            if (Mathf.Abs(s.boss.Inclinaison - angle) > TOLERANCE_DE_L_ANGLE)
                throw new InvalidOperationException("le boss penche de " + s.boss.Inclinaison + " degrés au lieu de " + angle);
            if (s.boss.Zones.Count != 0) throw new InvalidOperationException("il reste " + s.boss.Zones.Count + " zone(s) pendant le chancellement");
            s.barre.Actualiser();
            if (s.barre.Allumee(1)) throw new InvalidOperationException("la part du refrain est encore allumée pendant le chancellement");
            if (!s.barre.Visible) throw new InvalidOperationException("la barre du boss ne se voit pas pendant le chancellement");
            VerifierLeBandeau(s);
            Cadrer(camera, PointsDuBossEtDuHeros(s));
            foreach (var image in Attendre(IMAGES_DE_POSE)) yield return null;
            VerifierQueCelaSeVoit(camera, "le boss", s.boss.Corps.transform.position);
            VerifierQueCelaSeVoit(camera, "le héros", s.heros.transform.position);
        }

        [ScenarioDeCapture("boss", "e-pont")]
        static IEnumerator Pont(Camera camera)
        {
            var s = Retrouver();
            if (source == null || s.boss.Combat == null || !s.boss.Combat.Chancelle) throw new InvalidOperationException("« d-chancelle » n'a pas laissé le boss chancelant : « e-pont » se joue après lui");

            foreach (var image in VersLaSectionSuivante(s, 2)) yield return null;
            // Une salve est un tir : entre le départ de son trait et sa frappe, le trait se voit. À la moitié exacte de son
            // annonce, il n'est pas encore parti : la photo se prend entre son départ et sa frappe.
            foreach (var image in TrouverLaMiAnnonce(s, "salve", true)) yield return null;
            Cadrer(camera, PointsDuBossEtDuHeros(s).Concat(PointsDeLaZone(s, zone)).ToList());
            foreach (var image in Attendre(IMAGES_DE_POSE)) yield return null;

            VerifierLaZone(s, camera, 2, true);
            VerifierLaBarre(s, 2);
            VerifierLeBandeau(s);
            VerifierQueCelaSeVoit(camera, "le boss", s.boss.Corps.transform.position);
            VerifierQueCelaSeVoit(camera, "le héros", s.heros.transform.position);
        }

        [ScenarioDeCapture("boss", "f-final")]
        static IEnumerator Final(Camera camera)
        {
            var s = Retrouver();
            if (source == null || s.boss.Combat == null || s.boss.Combat.Phase != 2) throw new InvalidOperationException("« e-pont » n'a pas laissé le pont en cours : « f-final » se joue après lui");

            foreach (var image in ViderLaPartEtAllerALaSection(s, 3)) yield return null;
            foreach (var image in TrouverDeuxZonesVisibles(s)) yield return null;
            var points = PointsDuBossEtDuHeros(s);
            foreach (var posee in s.boss.Zones.Where(z => z != null && z.Visible).ToList()) points.AddRange(PointsDeLaZone(s, posee));
            Cadrer(camera, points);
            foreach (var image in Attendre(IMAGES_DE_POSE)) yield return null;

            var visibles = s.boss.Zones.Where(z => z != null && z.Visible).ToList();
            if (visibles.Count < 2) throw new InvalidOperationException("une seule zone se voit (" + visibles.Count + ") : la photo ne montre pas deux annonces ensemble");
            foreach (var z in visibles) VerifierQueCelaSeVoit(camera, "la zone « " + z.Nom + " »", new Vector3(z.Attaque.Centre.x, s.boss.arrivee.position.y, z.Attaque.Centre.y));
            VerifierLaBarre(s, 3);
            VerifierLeBandeau(s);
            VerifierQueCelaSeVoit(camera, "le boss", s.boss.Corps.transform.position);
            VerifierQueCelaSeVoit(camera, "le héros", s.heros.transform.position);
        }

        [ScenarioDeCapture("boss", "g-vaincu")]
        static IEnumerator Vaincu(Camera camera)
        {
            var s = Retrouver();
            if (source == null || s.boss.Combat == null || s.boss.Combat.Phase != 3) throw new InvalidOperationException("« f-final » n'a pas laissé le final en cours : « g-vaincu » se joue après lui");
            if (s.fin.Ouvert) throw new InvalidOperationException("l'écran de fin est ouvert avant la chute du boss");

            // Le temps du jeu reste arrêté : l'écran de fin se joue en temps non mis à l'échelle.
            ViderLaPart(s);
            if (!s.boss.Vaincu) throw new InvalidOperationException("la part du final vidée, le boss ne tombe pas");
            foreach (var image in Attendre(IMAGES_DE_POSE + IMAGES_DE_POSE)) yield return null;
            s.fin.Actualiser();
            s.bandeau.Actualiser();
            s.barre.Actualiser();
            s.panneau.Actualiser();

            if (!s.fin.Ouvert) throw new InvalidOperationException("le boss tombé, l'écran de fin ne s'ouvre pas");
            if (!s.fin.AuBoss) throw new InvalidOperationException("l'écran de fin ne s'ouvre pas en mode boss");
            if (s.fin.Titre == null || s.fin.Titre.text != EcranDeFin.TITRE_DU_BOSS)
                throw new InvalidOperationException("le titre de l'écran de fin est « " + (s.fin.Titre != null ? s.fin.Titre.text : "aucun") + " » au lieu de « " + EcranDeFin.TITRE_DU_BOSS + " »");
            if (s.fin.Salles.gameObject.activeSelf) throw new InvalidOperationException("la ligne des salles se voit pour le boss vaincu : « " + s.fin.Salles.text + " »");
            if (string.IsNullOrEmpty(s.fin.Duree.text) || !s.fin.Duree.text.StartsWith("Durée") || !Regex.IsMatch(s.fin.Duree.text, @"^Durée : \d+ min \d\d s$") || s.fin.SecondesJouees <= 0)
                throw new InvalidOperationException("l'écran de fin ne dit pas la durée du combat : « " + s.fin.Duree.text + " »");
            if (!Regex.IsMatch(s.fin.Meilleur.text, @"^Meilleur combo : \d+$")) throw new InvalidOperationException("l'écran de fin ne dit pas un meilleur combo : « " + s.fin.Meilleur.text + " »");
            if (s.fin.Toile == null || !s.fin.Toile.enabled || !s.fin.Toile.gameObject.activeInHierarchy) throw new InvalidOperationException("la toile de l'écran de fin n'est pas à l'écran");
            if (s.boss.Corps != null && s.boss.Corps.Visible) throw new InvalidOperationException("le corps du boss se voit encore, le boss tombé");
            if (s.bandeau.Visible) throw new InvalidOperationException("le bandeau parle sous l'écran de fin : « " + s.bandeau.Phrase + " »");
            if (s.barre.Visible) throw new InvalidOperationException("la barre du boss se voit sous l'écran de fin");
            if (s.panneau.Visible || s.panneau.RappelVisible) throw new InvalidOperationException("le panneau des commandes se voit sous l'écran de fin");
            if (s.mots.MotDuBoss.Length != 0) throw new InvalidOperationException("le mot du boss se voit sous l'écran de fin");
        }

        // ----- l'horloge, pas à pas -----

        // L'instant du morceau en cours, en secondes depuis son premier échantillon.
        static double Instant(Scene s) => source.TempsDsp - s.horloge.Depart;

        // Un pas de l'horloge : une part de temps du morceau en cours.
        static double Pas(Scene s) => 60.0 / s.horloge.Horloge.Carte.Tempo / PAS_PAR_TEMPS;

        static long TempsEnCours(Scene s) => s.horloge.Horloge.TempsEnCours(s.horloge.EchantillonsJoues);

        // Pose l'horloge à `instant` du morceau en cours.
        static void Poser(Scene s, double instant)
        {
            source.TempsDsp = s.horloge.Depart + instant;
        }

        // Avance l'horloge jusqu'à `jusqua` par pas d'une part de temps, une image chacun : le héros est soigné après chaque pas,
        // et le scénario échoue s'il est tombé. L'horloge ne recule jamais.
        static IEnumerable Avancer(Scene s, double jusqua)
        {
            double instant = Instant(s);
            if (jusqua < instant - 1e-9) throw new InvalidOperationException("l'horloge devrait reculer, de " + instant + " à " + jusqua + " s");
            double pas = Pas(s);
            while (instant < jusqua)
            {
                instant = Math.Min(jusqua, instant + pas);
                Poser(s, instant);
                yield return null;
                SoignerLeHeros(s);
            }
        }

        static void SoignerLeHeros(Scene s)
        {
            if (s.heros.Tombe) throw new InvalidOperationException("le héros est tombé pendant que le scénario menait l'horloge, à l'instant " + Instant(s) + " s");
            s.heros.Soigner();
        }

        static IEnumerable Attendre(int images)
        {
            for (int i = 0; i < images; i++) yield return null;
        }

        // Avance jusqu'à l'entrée de la première phase du combat.
        static IEnumerable AttendreLaPremierePhase(Scene s)
        {
            for (int pas = 0; s.boss.Combat == null || s.boss.Combat.Phase < 0; pas++)
            {
                if (pas > PAS_MAX) throw new InvalidOperationException("le boss n'entre pas dans sa première phase");
                foreach (var image in Avancer(s, Instant(s) + Pas(s))) yield return null;
            }
        }

        // Un coup du héros qui vide la part entendue.
        static void ViderLaPart(Scene s) => s.boss.Corps.Encaisser(s.heros.reglages, COUP_QUI_VIDE, true);

        // Vide la part entendue, puis mène l'horloge jusqu'à la section suivante.
        static IEnumerable ViderLaPartEtAllerALaSection(Scene s, int phase)
        {
            ViderLaPart(s);
            if (!s.boss.Combat.Chancelle) throw new InvalidOperationException("la part vidée ne fait pas chanceler le boss");
            foreach (var image in VersLaSectionSuivante(s, phase)) yield return null;
        }

        // Mène l'horloge au premier échantillon de la section demandée (le dernier changement du plan des sections), puis laisse
        // quelques images au boss pour entrer dans sa phase.
        static IEnumerable VersLaSectionSuivante(Scene s, int phase)
        {
            var changements = s.horloge.PlanDesSections.Changements;
            if (changements.Count == 0 || changements[changements.Count - 1].Section != phase)
                throw new InvalidOperationException("la section de la phase " + phase + " n'est pas demandée au morceau");
            double instant = changements[changements.Count - 1].Echantillon / (double)FREQUENCE;
            foreach (var image in Avancer(s, instant)) yield return null;
            foreach (var image in Attendre(IMAGES_DE_POSE)) yield return null;
            if (s.boss.Combat.Phase != phase) throw new InvalidOperationException("le boss est en phase " + s.boss.Combat.Phase + " au lieu de " + phase);
        }

        // Avance par pas jusqu'à ce que le boss ait posé la zone de l'attaque `nom`, puis pose l'horloge au milieu de son
        // annonce ; pour un tir (`entreLeDepartEtLaFrappe`), entre le départ de son trait et sa frappe.
        static IEnumerable TrouverLaMiAnnonce(Scene s, string nom, bool entreLeDepartEtLaFrappe)
        {
            zone = null;
            for (int pas = 0; zone == null; pas++)
            {
                if (pas > PAS_MAX) throw new InvalidOperationException("le boss ne pose aucune zone « " + nom + " »");
                foreach (var image in Avancer(s, Instant(s) + Pas(s))) yield return null;
                zone = s.boss.Zones.FirstOrDefault(z => z != null && z.Nom == nom && z.Visible && !z.Frappee);
            }
            var a = zone.Attaque;
            double debut = entreLeDepartEtLaFrappe ? a.InstantDuDepart : a.InstantDuDebut;
            double instant = debut + (a.InstantDeLaFrappe - debut) * MILIEU_DE_L_ANNONCE;
            if (instant < Instant(s)) throw new InvalidOperationException("la zone « " + nom + " » est déjà passée à mi-annonce à l'instant " + Instant(s) + " s");
            foreach (var image in Avancer(s, instant)) yield return null;
            foreach (var image in Attendre(IMAGES_DE_POSE)) yield return null;
            if (zone == null) throw new InvalidOperationException("la zone « " + nom + " » a disparu avant sa photo");
        }

        // Avance par pas jusqu'à ce que deux zones se voient ensemble, puis pose l'horloge au milieu du temps où elles se voient
        // toutes les deux : de l'annonce de la plus récente à la frappe de la plus ancienne.
        static IEnumerable TrouverDeuxZonesVisibles(Scene s)
        {
            for (int pas = 0; ; pas++)
            {
                if (pas > PAS_MAX) throw new InvalidOperationException("le final ne montre jamais deux zones ensemble");
                foreach (var image in Avancer(s, Instant(s) + Pas(s))) yield return null;
                var visibles = s.boss.Zones.Where(z => z != null && z.Visible && !z.Frappee).OrderBy(z => z.Attaque.InstantDuDebut).ToList();
                if (visibles.Count < 2) continue;
                var recente = visibles[visibles.Count - 1];
                double frappeDeLAncienne = visibles.Min(z => z.Attaque.InstantDeLaFrappe);
                double instant = (recente.Attaque.InstantDuDebut + frappeDeLAncienne) / 2;
                if (instant < Instant(s)) continue;
                foreach (var image in Avancer(s, instant)) yield return null;
                foreach (var image in Attendre(IMAGES_DE_POSE)) yield return null;
                yield break;
            }
        }

        // ----- ce que le scénario lit -----

        static void VerifierLaZone(Scene s, Camera camera, int phase, bool tir)
        {
            if (s.boss.Combat.Phase != phase) throw new InvalidOperationException("le boss est en phase " + s.boss.Combat.Phase + " au lieu de " + phase);
            if (zone == null) throw new InvalidOperationException("aucune zone n'est posée");
            if (!s.boss.Zones.Contains(zone)) throw new InvalidOperationException("la zone « " + zone.Nom + " » n'est plus posée");
            if (!zone.Visible) throw new InvalidOperationException("la zone « " + zone.Nom + " » ne se voit pas");
            if (tir)
            {
                if (!zone.TraitVisible) throw new InvalidOperationException("le trait de la zone « " + zone.Nom + " » ne se voit pas");
                return;
            }
            if (Mathf.Abs(zone.PartRemplie - MILIEU_DE_L_ANNONCE) > TOLERANCE_DE_LA_PART)
                throw new InvalidOperationException("la zone « " + zone.Nom + " » est remplie à " + zone.PartRemplie + " au lieu de la moitié");
            var centre = zone.Attaque.Centre;
            VerifierQueCelaSeVoit(camera, "la zone « " + zone.Nom + " »", new Vector3(centre.x, s.boss.arrivee.position.y, centre.y));
        }

        // La barre se voit, et sa part `phase` seule est allumée.
        static void VerifierLaBarre(Scene s, int phase)
        {
            s.barre.Actualiser();
            if (!s.barre.Visible) throw new InvalidOperationException("la barre du boss ne se voit pas");
            if (s.barre.Fonds.Count != s.boss.Plan.Phases.Count) throw new InvalidOperationException("la barre n'a pas une part par phase");
            for (int i = 0; i < s.barre.Fonds.Count; i++)
                if (s.barre.Allumee(i) != (i == phase)) throw new InvalidOperationException("la part " + i + " de la barre est " + (s.barre.Allumee(i) ? "allumée" : "éteinte") + " pendant la phase " + phase);
            if (s.barre.Remplissage(phase) <= 0) throw new InvalidOperationException("la part allumée de la barre est vide");
        }

        static void VerifierLeBandeau(Scene s)
        {
            s.bandeau.Actualiser();
            if (s.bandeau.Phrase != BandeauDeLArene.PHRASE_DU_BOSS)
                throw new InvalidOperationException("le bandeau dit « " + s.bandeau.Phrase + " » au lieu de « " + BandeauDeLArene.PHRASE_DU_BOSS + " »");
            if (!s.bandeau.Visible) throw new InvalidOperationException("le bandeau ne se voit pas");
        }

        static void VerifierLeCablage(Scene s)
        {
            var boss = s.boss;
            if (boss.heros != s.heros || boss.horloge != s.horloge || boss.salle != s.salle) throw new InvalidOperationException("le boss ne suit pas le héros, le morceau et la salle de la scène");
            if (s.bandeau.boss != boss) throw new InvalidOperationException("le bandeau n'est pas relié au boss");
            if (s.barre.boss != boss) throw new InvalidOperationException("la barre n'est pas reliée au boss");
            if (s.mots.boss != boss) throw new InvalidOperationException("les mots des portes ne sont pas reliés au boss");
            if (s.panneau.boss != boss) throw new InvalidOperationException("le panneau des commandes n'est pas relié au boss");
            if (s.fin.boss != boss) throw new InvalidOperationException("l'écran de fin n'est pas relié au boss");
            if (s.mort.boss != boss) throw new InvalidOperationException("l'écran de mort n'est pas relié au boss");
        }

        // ----- le cadrage -----

        // Le point d'écran de `point` pour la caméra, sur l'écran de la capture : x et y en parts de la largeur et de la hauteur
        // depuis le coin bas gauche, z la distance le long de l'axe de visée. Un point derrière la caméra est une erreur.
        static Vector3 Ecran(Camera camera, Vector3 point)
        {
            var projection = Matrix4x4.Perspective(camera.fieldOfView, (float)Capture.LARGEUR / Capture.HAUTEUR, camera.nearClipPlane, camera.farClipPlane);
            var clip = projection * camera.worldToCameraMatrix * new Vector4(point.x, point.y, point.z, 1);
            if (!(clip.w > 0)) throw new InvalidOperationException("le point " + point + " est derrière la caméra");
            return new Vector3((clip.x / clip.w + 1) / 2, (clip.y / clip.w + 1) / 2, clip.w);
        }

        // Déplace la caméra, dans son propre plan, pour que la boîte qui contient les points soit au milieu de l'image : elle
        // garde sa rotation, donc le recul et l'angle de la scène. Elle suit le héros à ce nouvel écart.
        internal static void Cadrer(Camera camera, IReadOnlyList<Vector3> points)
        {
            if (points.Count == 0) throw new InvalidOperationException("aucun point à cadrer");
            for (int tour = 0; tour < TOURS_DE_CADRAGE; tour++)
            {
                float xMin = float.MaxValue, xMax = float.MinValue, yMin = float.MaxValue, yMax = float.MinValue, profondeur = 0;
                foreach (var point in points)
                {
                    var e = Ecran(camera, point);
                    xMin = Mathf.Min(xMin, e.x);
                    xMax = Mathf.Max(xMax, e.x);
                    yMin = Mathf.Min(yMin, e.y);
                    yMax = Mathf.Max(yMax, e.y);
                    profondeur += e.z;
                }
                profondeur /= points.Count;
                float hauteur = 2 * profondeur * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad / 2);
                float largeur = hauteur * Capture.LARGEUR / Capture.HAUTEUR;
                float versLaDroite = ((xMin + xMax) / 2 - 0.5f) * largeur;
                float versLeHaut = ((yMin + yMax) / 2 - 0.5f) * hauteur;
                camera.transform.position += camera.transform.right * versLaDroite + camera.transform.up * versLeHaut;
            }
        }

        // Un sujet de la photo est dans l'image, hors du bas que la barre du boss prend.
        static void VerifierQueCelaSeVoit(Camera camera, string quoi, Vector3 point)
        {
            var e = Ecran(camera, point);
            if (e.x < MARGE_DES_COTES || e.x > 1 - MARGE_DES_COTES || e.y < MARGE_DU_BAS || e.y > 1 - MARGE_DU_HAUT)
                throw new InvalidOperationException(quoi + " sort du cadre : il est en (" + e.x.ToString("0.00") + ", " + e.y.ToString("0.00") + ") de l'image");
        }

        // Les pieds, le milieu et la tête d'un corps tenu par un contrôleur de personnage.
        internal static IEnumerable<Vector3> PointsDUnCorps(Transform corps, CharacterController controleur)
        {
            var centre = corps.TransformPoint(controleur.center);
            yield return centre - Vector3.up * controleur.height / 2;
            yield return centre;
            yield return centre + Vector3.up * controleur.height / 2;
        }

        static List<Vector3> PointsDuHeros(Scene s) => PointsDUnCorps(s.heros.transform, s.heros.Corps).ToList();

        // Le boss et le héros : de quoi voir leurs deux corps, et la distance qui les sépare.
        static List<Vector3> PointsDuBossEtDuHeros(Scene s)
        {
            if (s.boss.Corps == null) throw new InvalidOperationException("le boss n'a pas de corps à cadrer");
            var points = PointsDuHeros(s);
            points.AddRange(PointsDUnCorps(s.boss.Corps.transform, s.boss.Corps.CorpsDuControleur));
            return points;
        }

        // Le centre et quatre points du bord d'un disque posé au sol.
        static IEnumerable<Vector3> PointsDUnCercle(Vector3 centre, float rayon)
        {
            yield return centre;
            yield return centre + Vector3.right * rayon;
            yield return centre + Vector3.left * rayon;
            yield return centre + Vector3.forward * rayon;
            yield return centre + Vector3.back * rayon;
        }

        // Les points au sol d'une zone : le centre et le bord d'un disque ; le départ d'un couloir, ses côtés et son bout, que
        // la longueur cadrée borne.
        static List<Vector3> PointsDeLaZone(Scene s, ZoneDuBoss z)
        {
            var a = z.Attaque;
            float sol = s.boss.arrivee.position.y;
            Vector3 Au(Vector2 v) => new Vector3(v.x, sol, v.y);
            var points = new List<Vector3>();
            if (a.Forme == FormeDeLaZone.Disque)
            {
                points.AddRange(PointsDUnCercle(Au(a.Centre), a.Rayon));
                return points;
            }
            var bout = a.Centre + a.Direction * Mathf.Min(a.Longueur, LONGUEUR_CADREE_M);
            var cote = new Vector2(-a.Direction.y, a.Direction.x) * a.DemiLargeur;
            points.Add(Au(a.Centre + cote));
            points.Add(Au(a.Centre - cote));
            points.Add(Au(bout + cote));
            points.Add(Au(bout - cote));
            return points;
        }

        static Scene Retrouver() => new Scene
        {
            heros = Retrouver<ControleDuHeros>(),
            salle = Retrouver<ControleDeLaSalle>(),
            run = Retrouver<ControleDeLaRun>(),
            horloge = Retrouver<HorlogeDuMorceau>(),
            boss = Retrouver<ControleDuBoss>(),
            barre = Retrouver<BarreDuBoss>(),
            bandeau = Retrouver<BandeauDeLArene>(),
            mots = Retrouver<MotsDesPortes>(),
            panneau = Retrouver<PanneauDesCommandes>(),
            fin = Retrouver<EcranDeFin>(),
            mort = Retrouver<EcranDeMort>(),
        };

        static T Retrouver<T>() where T : UnityEngine.Object
        {
            var trouve = UnityEngine.Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
