using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Larsen.Coeur;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // L'ambiance de l'arène (groupe « ambiance » : `-larsenScenario ambiance`), six photos dans l'ordre de leur nom ; ce que
    // l'une laisse dans la scène, la suivante le reprend. La scène, la run, le boss, l'ambiance, son décor et la neige sont ceux
    // du jeu : rien n'est fabriqué à la main, sauf le témoin de la zone du danger. Les cinq premières photos ont la même vue de
    // trois quarts, qui montre le sol, au moins un feu du décor des salles (qui porte la lueur qui bat), le témoin et le héros. La
    // neige légère tombe sur chacune : chaque photo échoue si la scène n'a pas exactement une neige, si elle ne montre aucun
    // flocon, ou si le témoin ne porte pas la matière du danger du catalogue (le vert spectral, qui doit se lire sur la neige).
    //   - « 1-salle-creux » : la run n'est pas partie, le morceau des salles est entre deux temps, au creux du battement : le
    //     lieu est la salle, le fondu est fini, le battement est nul. Le témoin de la zone du danger est posé sur la neige : un
    //     disque dessiné comme la zone d'un ennemi de contact, avec la matière du danger du catalogue, à moitié rempli. Il reste
    //     dans la scène pour les photos suivantes : c'est lui qui prouve que l'ambiance ne masque ni ne délave le danger.
    //   - « 2-salle-sommet » : l'horloge est pile sur le premier temps d'une mesure : le battement vaut l'amplitude du battement
    //     accentée, au plafond près.
    //   - « 3-halte » : la run est menée de son cercle à sa halte, salles nettoyées et portes prises : le lieu est la halte, le
    //     fondu est fini.
    //   - « 4-boss-couplet » : la relance clôt la run et rend le cercle du boss ; le héros y entre, le combat s'engage et son
    //     morceau part ; le héros est remis face au boss. Le boss est dans son premier couplet, le fondu est fini : la lumière a
    //     la teinte de la première section.
    //   - « 5-boss-refrain » : la part du couplet est vidée et le refrain s'entend : la lumière a la teinte de la deuxième section,
    //     son fondu est fini.
    //   - « 6-champ-et-neige » : la scène de la photo précédente, vue de plus haut et de plus loin, de trois quarts, moins
    //     plongeante, dans la même direction : la salle entière, le témoin, le champ de neige au-delà des murets et la brume
    //     qui le ferme. Elle échoue si la brume n'est pas allumée et linéaire, si le champ manque, est éteint ou ne porte pas la
    //     matière du sol, si le haut de l'image n'est pas plus profond que le début de la brume, ou si le témoin, le sol ou tous
    //     les feux du décor sortent de l'image. C'est la dernière photo du groupe : la capture ne laisse aucune main après la
    //     photo, et le groupe se joue seul dans sa session ; la caméra reste donc là où la photo l'a mise.
    // L'horloge audio est figée sur une sortie muette et le temps du jeu arrêté : le scénario pose l'instant du morceau à la
    // main, et le fondu comme le battement, qui ne lisent que cette horloge, ne dépendent pas de la cadence de la capture. Le
    // boss ne marche pas ; il attaque peut-être, et le héros reçoit toute sa vie après chaque pas de l'horloge : il ne tombe pas.
    // Le mannequin est mis de côté, comme au boss : il se tient là où le boss arrive et où le héros lui fait face. Les zones que
    // les ennemis ont fabriquées avant le scénario sont éteintes.
    static class ScenarioAmbiance
    {
        const int FREQUENCE = 48000;
        // Les images laissées aux objets de la scène pour se mettre à jour après une pose ; le `LateUpdate` de l'ambiance en
        // demande au moins trois.
        const int IMAGES_DE_POSE = 6;
        const int IMAGES_POUR_ENTRER = 8;
        // Le pas de l'horloge au boss : une part de temps.
        const int PAS_PAR_TEMPS = 8;
        // Le plus de pas qu'une attente peut durer avant que le scénario la dise bloquée.
        const int PAS_MAX = 400;
        // Un coup du héros qui vide n'importe quelle part d'un seul coup.
        const float COUP_QUI_VIDE = 100000f;
        // Le héros se tient à cette distance du boss, au sud de son arrivée.
        const float DISTANCE_DU_HEROS_M = 5f;

        // La vue : la rotation de trois quarts de la scène, à cette distance de la cible. La cible est la part du demi-sol, vers
        // le nord-est, qui met le héros, le témoin et les feux du fond dans l'image.
        const float INCLINAISON = 50f;
        const float CAP = 45f;
        const float DISTANCE_M = 32f;
        const float PART_DE_LA_CIBLE = 0.35f;
        // Ce qu'un sujet laisse entre lui et le bord de l'image, en parts de l'image.
        const float MARGE_DE_L_IMAGE = 0.03f;
        // Le nombre de feux du décor des salles qui doivent être dans l'image.
        const int FEUX_AU_MOINS = 1;

        // La vue large du champ et de la brume : même cap, regard moins plongeant, visant le centre du sol, à cette distance.
        // Le sol de 20 m de côté, vu en diagonale, est large de 28 m de coin à coin : à 44 m de la cible, son coin le plus
        // proche est à 31,8 m de profondeur, 7,1 m sous l'axe (tangente 0,22, sous la limite de 0,25 de l'image avec sa marge),
        // et les coins de côté sont à 14,1 m de l'axe pour 44 m de profondeur (tangente 0,32, sous la limite de 0,45). Le
        // rayon du milieu du bord haut de l'image est à 15° sous l'horizon : il touche le champ à environ 82 m de profondeur,
        // bien au-delà du début de la brume.
        const float INCLINAISON_LARGE = 30f;
        const float DISTANCE_LARGE_M = 44f;

        // Le champ de neige : la racine de la scène qui continue le sol au-delà des murets.
        const string NOM_DU_CHAMP = "Champ de neige";

        // Le témoin : un disque de la zone de l'ennemi de contact, à cette distance à l'est du centre du sol, rempli de cette part.
        const string NOM_DU_TEMOIN = "Zone du danger témoin de l'ambiance";
        const string NOM_DU_CONTOUR = "Contour";
        const string NOM_DU_REMPLISSAGE = "Remplissage";
        const string TYPE_DU_CONTACT = "contact";
        const float DECALAGE_DU_TEMOIN_M = 3f;
        const float PART_REMPLIE_DU_TEMOIN = 0.5f;

        // Le creux : ce temps du morceau des salles, plus cette part de temps, bien après la fin du battement. Le sommet : le
        // premier début de mesure au moins à ce temps.
        const int TEMPS_DU_CREUX = 8;
        const double PART_DU_CREUX = 0.6;
        const int TEMPS_MINIMAL_DU_SOMMET = 12;
        // Le héros entre dans le cercle à cette part de temps après le temps en cours : au milieu d'un temps.
        const double PART_DE_L_ENTREE = 1.5;
        // Le héros franchit une porte quand il est posé à cette distance au-delà d'elle, le long de son axe z.
        const float AU_DELA_DE_LA_PORTE_M = 1.5f;
        // Les vagues d'une salle partent au plus tard ce nombre de temps après son ouverture ; chaque vague en laisse quatre de
        // plus avant que le nettoyage soit déclaré en retard.
        const int TEMPS_DE_L_OUVERTURE_AU_PLUS = 64;
        const int TEMPS_PAR_VAGUE_EN_PLUS = 4;

        const float TOLERANCE_DU_BATTEMENT = 1e-4f;
        const float TOLERANCE_DE_LA_TEINTE = 1e-3f;

        internal sealed class SourceAudioFigee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        // Une sortie qui ne joue rien : l'horloge figée ne se recale sur aucune source, au passage au morceau du boss non plus.
        internal sealed class SortieMuette : ISortieDuMorceau
        {
            public long Position => 0;
            public bool Joue => false;
            public void Programmer(AudioClip clip, double depart) { }
            public void Arreter() { }
        }

        // Ce que la scène porte et que les scénarios lisent.
        internal sealed class Scene
        {
            public ControleDuHeros heros;
            public ControleDeLaSalle salle;
            public ControleDeLaRun run;
            public HorlogeDuMorceau horloge;
            public ControleDuBoss boss;
            public AmbianceDeLArene ambiance;
            public Relance relance;
        }

        internal static SourceAudioFigee source;
        internal static float hauteurDuHeros;
        // Le témoin de la zone du danger, et le rayon de son disque.
        static GameObject temoin;
        static float rayonDuTemoin;

        // ----- les scénarios -----

        [ScenarioDeCapture("ambiance", "1-salle-creux")]
        internal static IEnumerator SalleAuCreux(Camera camera)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            var mannequin = Object.FindFirstObjectByType<Mannequin>();
            if (mannequin != null) mannequin.gameObject.SetActive(false);
            var s = Retrouver();
            VerifierLeCablage(s);
            if (!s.run.Preparer()) throw new InvalidOperationException("la run ne peut pas se jouer : " + s.run.Refus);
            if (!s.boss.Preparer()) throw new InvalidOperationException("le boss ne peut pas se jouer : " + s.boss.Refus);
            if (s.boss.Engage || s.run.Partie || s.salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la scène n'est pas au départ : « 1-salle-creux » se joue avant toute entrée");
            hauteurDuHeros = s.heros.transform.position.y;

            // Le morceau des salles repart sur une horloge audio figée, sans aucune source qui joue.
            Time.timeScale = 0f;
            source = new SourceAudioFigee { TempsDsp = 1 };
            s.horloge.FabriqueDesSorties = (rang, audio) => new SortieMuette();
            s.horloge.UtiliserLesPreferences(new PreferencesDuTemps(s.horloge.reglages, null));
            if (!s.horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");

            // Le fondu a eu tout son temps depuis le départ, sur l'horloge audio ; puis l'horloge est entre deux temps.
            double duree = DureeDUnTemps(s);
            source.TempsDsp = s.horloge.Depart + s.ambiance.reglages.dureeDuFondu + duree;
            yield return null;
            PoserAuTemps(s, TEMPS_DU_CREUX + PART_DU_CREUX);

            PoserLeTemoin(s);
            PoserLaCamera(camera);
            foreach (var image in Attendre(IMAGES_DE_POSE)) yield return null;

            VerifierLeLieu(s, AmbianceDeLArene.Lieu.Salle);
            long temps = TempsEnCours(s);
            if (temps != TEMPS_DU_CREUX) throw new InvalidOperationException("le morceau est au temps " + temps + " au lieu de " + TEMPS_DU_CREUX);
            if (s.ambiance.PartDuFondu != 1f) throw new InvalidOperationException("le fondu n'est pas fini : " + s.ambiance.PartDuFondu);
            if (s.ambiance.Battement != 0f) throw new InvalidOperationException("le battement vaut " + s.ambiance.Battement + " au creux du temps, au lieu de 0");
            VerifierLaVue(camera, s);
        }

        [ScenarioDeCapture("ambiance", "2-salle-sommet")]
        internal static IEnumerator SalleAuSommet(Camera camera)
        {
            var s = Retrouver();
            if (source == null || temoin == null) throw new InvalidOperationException("« 1-salle-creux » n'a pas figé l'horloge ni posé le témoin : « 2-salle-sommet » se joue après lui");
            int parMesure = BattementDeLAmbiance.TempsParMesure(s.horloge);
            if (parMesure <= 0) throw new InvalidOperationException("le morceau des salles ne dit pas ses temps par mesure : le premier temps d'une mesure n'existe pas");

            // Pile sur le premier temps d'une mesure : la forme du battement vaut 1.
            long sommet = (long)Math.Ceiling((double)TEMPS_MINIMAL_DU_SOMMET / parMesure) * parMesure;
            PoserAuTemps(s, sommet);
            foreach (var image in Attendre(IMAGES_DE_POSE)) yield return null;

            VerifierLeLieu(s, AmbianceDeLArene.Lieu.Salle);
            long temps = TempsEnCours(s);
            if (temps != sommet || temps % parMesure != 0) throw new InvalidOperationException("le morceau est au temps " + temps + " au lieu du premier temps de mesure, " + sommet);
            var r = s.ambiance.reglages;
            float attendu = Mathf.Min(r.amplitudeDuBattement * (1 + r.accentDeLaMesure), r.amplitudeMaximale);
            if (!(s.ambiance.Battement > 0f)) throw new InvalidOperationException("le battement est nul au sommet du premier temps d'une mesure");
            if (Mathf.Abs(s.ambiance.Battement - attendu) > TOLERANCE_DU_BATTEMENT)
                throw new InvalidOperationException("le battement vaut " + s.ambiance.Battement + " au sommet de la mesure au lieu de " + attendu);
            VerifierLaVue(camera, s);
        }

        [ScenarioDeCapture("ambiance", "3-halte")]
        internal static IEnumerator Halte(Camera camera)
        {
            var s = Retrouver();
            if (source == null || temoin == null) throw new InvalidOperationException("« 1-salle-creux » n'a pas figé l'horloge ni posé le témoin : « 3-halte » se joue après lui");
            if (s.run.Partie || s.salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la run est déjà partie : « 3-halte » se joue avant toute entrée");
            double duree = DureeDUnTemps(s);

            // Le héros entre dans le cercle au milieu d'un temps : la run part, et sa première salle s'ouvre sur le suivant.
            s.heros.Placer(s.salle.depart.position + Vector3.up * hauteurDuHeros);
            Physics.SyncTransforms();
            double temps = Math.Floor((source.TempsDsp - s.horloge.Depart) / duree);
            source.TempsDsp = s.horloge.Depart + (temps + PART_DE_L_ENTREE) * duree;
            yield return null;
            if (!s.run.Partie) throw new InvalidOperationException("le héros dans le cercle ne fait pas partir la run");
            if (s.salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("le héros dans le cercle ne lance pas la première salle : " + s.salle.Etat);

            // La première série : chaque salle nettoyée, puis la porte de la halte quand elle est proposée, sinon la première.
            int sallesDeLaSerie = s.run.Plan.Series[0].SallesJouees;
            for (int salles = 1; ; salles++)
            {
                if (salles > sallesDeLaSerie) throw new InvalidOperationException("la première série ne mène pas à la halte après " + sallesDeLaSerie + " salle(s) : " + DirePortes(s));
                foreach (var image in NettoyerLaSalle(s)) yield return null;
                int porte = IndiceDeLaPorte(s);
                bool versLaHalte = s.run.Run.Portes[porte].Destination == DestinationDePorte.Halte;
                foreach (var image in PasserLaPorte(s, porte)) yield return null;
                if (versLaHalte) break;
            }
            if (!s.run.EnHalte || !s.salle.EnHalte || s.salle.Etat != EtatDeLaSalle.Nettoyee) throw new InvalidOperationException("la porte de la dernière salle de la série ne mène pas à la halte : " + s.run.Run.Etat + ", " + s.salle.Etat);

            // À la halte, aucun ennemi n'est là ni n'entre ; le fondu passe sur l'horloge audio, un temps par image.
            temps = Math.Floor((source.TempsDsp - s.horloge.Depart) / duree);
            int tempsDuFondu = (int)Math.Ceiling(s.ambiance.reglages.dureeDuFondu / duree) + 1;
            for (int i = 0; i < tempsDuFondu; i++)
            {
                if (s.salle.EnnemisVivants != 0 || s.salle.VaguesParties != 0) throw new InvalidOperationException("un ennemi est entré à la halte au temps " + i);
                temps += 1;
                source.TempsDsp = s.horloge.Depart + temps * duree;
                yield return null;
            }
            foreach (var image in Attendre(IMAGES_DE_POSE)) yield return null;

            if (!s.run.EnHalte) throw new InvalidOperationException("la run a quitté la halte");
            VerifierLeLieu(s, AmbianceDeLArene.Lieu.Halte);
            if (s.ambiance.PartDuFondu != 1f) throw new InvalidOperationException("le fondu n'est pas fini : " + s.ambiance.PartDuFondu);
            VerifierLaVue(camera, s);
        }

        [ScenarioDeCapture("ambiance", "4-boss-couplet")]
        static IEnumerator BossCouplet(Camera camera)
        {
            var s = Retrouver();
            if (source == null || temoin == null || !s.run.EnHalte) throw new InvalidOperationException("« 3-halte » n'a pas laissé la run à la halte : « 4-boss-couplet » se joue après lui");

            // La relance : la run est close, le cercle du boss revient, l'ambiance de la salle aussi.
            s.relance.Relancer();
            if (s.run.Partie) throw new InvalidOperationException("la relance ne clôt pas la run");
            if (!s.boss.CercleOuvert) throw new InvalidOperationException("la relance ne rend pas le cercle du boss");
            if (s.ambiance.LieuEnCours != AmbianceDeLArene.Lieu.Salle) throw new InvalidOperationException("la relance ne rend pas l'ambiance de la salle : " + s.ambiance.LieuEnCours);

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
            foreach (var image in AttendreLaPremierePhase(s)) yield return null;
            if (s.boss.Combat.Phase != 0) throw new InvalidOperationException("le boss est en phase " + s.boss.Combat.Phase + " au lieu de 0");

            // Le fondu vers l'ambiance du boss a eu tout son temps sur l'horloge audio.
            foreach (var image in Avancer(s, Instant(s) + s.ambiance.reglages.dureeDuFondu + Pas(s))) yield return null;
            foreach (var image in Attendre(IMAGES_DE_POSE)) yield return null;

            VerifierLeLieu(s, AmbianceDeLArene.Lieu.Boss);
            VerifierLaSection(s, 0);
            VerifierLaVue(camera, s);
        }

        [ScenarioDeCapture("ambiance", "5-boss-refrain")]
        static IEnumerator BossRefrain(Camera camera)
        {
            var s = Retrouver();
            if (source == null || s.boss.Combat == null || s.boss.Combat.Phase != 0) throw new InvalidOperationException("« 4-boss-couplet » n'a pas laissé le couplet en cours : « 5-boss-refrain » se joue après lui");

            // La part du couplet est vidée : l'horloge va au premier échantillon du refrain, puis le fondu passe.
            ViderLaPart(s);
            if (!s.boss.Combat.Chancelle) throw new InvalidOperationException("la part vidée ne fait pas chanceler le boss");
            foreach (var image in VersLaSectionSuivante(s, 1)) yield return null;
            foreach (var image in Avancer(s, Instant(s) + s.ambiance.reglages.dureeDuFondu + Pas(s))) yield return null;
            foreach (var image in Attendre(IMAGES_DE_POSE)) yield return null;

            VerifierLeLieu(s, AmbianceDeLArene.Lieu.Boss);
            VerifierLaSection(s, 1);
            VerifierLaVue(camera, s);
        }

        [ScenarioDeCapture("ambiance", "6-champ-et-neige")]
        static IEnumerator ChampEtNeige(Camera camera)
        {
            var s = Retrouver();
            if (source == null || temoin == null) throw new InvalidOperationException("« 1-salle-creux » n'a pas figé l'horloge ni posé le témoin : « 6-champ-et-neige » se joue après lui");

            // La scène ne change pas ; seule la caméra monte et recule. Le suivi du héros reprend son écart là où elle est.
            PoserLaCameraLarge(camera);
            foreach (var image in Attendre(IMAGES_DE_POSE)) yield return null;

            if (s.heros.Tombe) throw new InvalidOperationException("le héros est tombé");
            VerifierLaNeigeEtLeTemoin(s);
            VerifierLaBrumeEtLeChamp(camera);
            VerifierLaSalleEntiere(camera, s);
        }

        // ----- l'horloge, pas à pas -----

        internal static double DureeDUnTemps(Scene s) => 60.0 / s.horloge.Horloge.Carte.Tempo;

        // Pose l'horloge au temps `temps` du morceau des salles (fractionnaire : entre deux temps).
        static void PoserAuTemps(Scene s, double temps)
        {
            source.TempsDsp = s.horloge.Depart + temps * DureeDUnTemps(s);
        }

        internal static long TempsEnCours(Scene s) => s.horloge.Horloge.TempsEnCours(s.horloge.EchantillonsJoues);

        // L'instant du morceau en cours, en secondes depuis son premier échantillon.
        internal static double Instant(Scene s) => source.TempsDsp - s.horloge.Depart;

        // Pose l'horloge figée à `instant`, en secondes depuis le premier échantillon du morceau en cours ; elle ne recule
        // jamais. Elle doit avoir été figée par « 1-salle-creux » ou par un scénario qui le rejoue.
        internal static void PoserALInstant(Scene s, double instant)
        {
            if (source == null) throw new InvalidOperationException("l'horloge n'est pas figée : un scénario qui rejoue « 1-salle-creux » doit passer avant");
            if (instant < Instant(s) - 1e-9) throw new InvalidOperationException("l'horloge devrait reculer, de " + Instant(s) + " à " + instant + " s");
            source.TempsDsp = s.horloge.Depart + instant;
        }

        // Un pas de l'horloge : une part de temps du morceau en cours.
        internal static double Pas(Scene s) => 60.0 / s.horloge.Horloge.Carte.Tempo / PAS_PAR_TEMPS;

        // Avance l'horloge jusqu'à `jusqua` par pas d'une part de temps, une image chacun : le héros est soigné après chaque pas,
        // et le scénario échoue s'il est tombé. L'horloge ne recule jamais.
        internal static IEnumerable Avancer(Scene s, double jusqua)
        {
            double instant = Instant(s);
            if (jusqua < instant - 1e-9) throw new InvalidOperationException("l'horloge devrait reculer, de " + instant + " à " + jusqua + " s");
            double pas = Pas(s);
            while (instant < jusqua)
            {
                instant = Math.Min(jusqua, instant + pas);
                source.TempsDsp = s.horloge.Depart + instant;
                yield return null;
                if (s.heros.Tombe) throw new InvalidOperationException("le héros est tombé pendant que le scénario menait l'horloge, à l'instant " + Instant(s) + " s");
                s.heros.Soigner();
            }
        }

        internal static IEnumerable Attendre(int images)
        {
            for (int i = 0; i < images; i++) yield return null;
        }

        // Avance jusqu'à l'entrée de la première phase du combat.
        internal static IEnumerable AttendreLaPremierePhase(Scene s)
        {
            for (int pas = 0; s.boss.Combat == null || s.boss.Combat.Phase < 0; pas++)
            {
                if (pas > PAS_MAX) throw new InvalidOperationException("le boss n'entre pas dans sa première phase");
                foreach (var image in Avancer(s, Instant(s) + Pas(s))) yield return null;
            }
        }

        // Un coup du héros qui vide la part entendue.
        static void ViderLaPart(Scene s) => s.boss.Corps.Encaisser(s.heros.reglages, COUP_QUI_VIDE, true);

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

        // ----- les gestes de la run -----

        // Nettoie la salle en cours : à chaque image, tous les ennemis vivants tombent, puis l'horloge avance d'un temps ; la
        // coroutine s'arrête à l'image où la salle est nettoyée.
        internal static IEnumerable NettoyerLaSalle(Scene s)
        {
            string nom = s.run.Run.Salle + " (salle " + s.run.NumeroDeLaSalle + ")";
            if (s.run.Run.Etat != EtatDeRun.EnSalle || s.salle.Etat != EtatDeLaSalle.Combat) throw new InvalidOperationException("la salle " + nom + " n'est pas en combat : " + s.salle.Etat);
            double duree = DureeDUnTemps(s);
            double temps = Math.Floor((source.TempsDsp - s.horloge.Depart) / duree);
            int bornes = TEMPS_DE_L_OUVERTURE_AU_PLUS + TEMPS_PAR_VAGUE_EN_PLUS * s.salle.NombreDeVagues;
            int tour = 0;
            while (s.salle.Etat == EtatDeLaSalle.Combat)
            {
                if (tour++ >= bornes) throw new InvalidOperationException("la salle " + nom + " n'est pas nettoyée après " + bornes + " temps : " + s.salle.EnnemisVivants + " ennemi(s), " + s.salle.VaguesParties + " vague(s) sur " + s.salle.NombreDeVagues);
                if (s.heros.Tombe) throw new InvalidOperationException("le héros est tombé dans la salle " + nom);
                foreach (var ennemi in s.salle.Ennemis.ToList()) ennemi.Encaisser(s.heros.reglages, ennemi.reglages.pointsDeVie);
                temps += 1;
                source.TempsDsp = s.horloge.Depart + temps * duree;
                yield return null;
            }
            if (s.salle.Etat != EtatDeLaSalle.Nettoyee || s.run.Run.Etat != EtatDeRun.SurLeSeuil) throw new InvalidOperationException("la salle " + nom + " n'est pas nettoyée : " + s.salle.Etat + ", " + s.run.Run.Etat);
        }

        // L'indice de la porte vers la halte quand la run la propose, sinon de la première porte.
        internal static int IndiceDeLaPorte(Scene s)
        {
            var portes = s.run.Run.Portes;
            if (portes.Count == 0) throw new InvalidOperationException("la run ne propose aucune porte : " + DirePortes(s));
            for (int i = 0; i < portes.Count; i++)
                if (portes[i].Destination == DestinationDePorte.Halte) return i;
            return 0;
        }

        // Fait franchir la porte `i` : le héros est posé au-delà d'elle, le long de son axe z, une image passe, puis le passage
        // qu'elle lance se joue sur l'horloge figée jusqu'au voile levé (`PassageDesCaptures`). Après elle, la run n'est plus
        // dans l'état où elle était, et l'horloge a avancé : le temps des gestes qui suivent se relit sur `source`.
        internal static IEnumerable PasserLaPorte(Scene s, int i)
        {
            var run = s.run.Run;
            var avant = run.Etat;
            if (avant != EtatDeRun.SurLeSeuil && avant != EtatDeRun.ALaHalte) throw new InvalidOperationException("la run ne propose aucune porte : " + avant);
            if (i < 0 || i >= run.Portes.Count) throw new InvalidOperationException("la porte " + i + " n'existe pas : " + DirePortes(s));
            var battant = i == 0 ? s.salle.porte : s.salle.secondePorte;
            if (battant == null || !battant.Ouverte) throw new InvalidOperationException("la porte " + i + " n'est pas ouverte : " + DirePortes(s));

            var porte = run.Portes[i];
            var au = battant.transform.position + battant.transform.forward * AU_DELA_DE_LA_PORTE_M;
            au.y = hauteurDuHeros;
            s.heros.Placer(au);
            Physics.SyncTransforms();
            yield return null;

            if (!s.run.EnPassage && s.run.Run == run && run.Etat == avant) throw new InvalidOperationException("le héros posé au-delà de la porte « " + MotsDesPortes.Mot(porte) + " » ne la franchit pas");
            foreach (var image in PassageDesCaptures.JusquAuVoileLeve(s.run, s.horloge, t => source.TempsDsp = t)) yield return null;
            if (s.run.Run != run || run.Etat == avant) throw new InvalidOperationException("le héros posé au-delà de la porte « " + MotsDesPortes.Mot(porte) + " » ne la franchit pas");
        }

        internal static string DirePortes(Scene s) => "portes de la run : [" + string.Join(", ", s.run.Run.Portes.Select(MotsDesPortes.Mot)) + "], état " + s.run.Run.Etat;

        // ----- ce que le scénario lit -----

        internal static void VerifierLeLieu(Scene s, AmbianceDeLArene.Lieu lieu)
        {
            if (s.ambiance.LieuEnCours != lieu) throw new InvalidOperationException("l'ambiance est celle du lieu « " + s.ambiance.LieuEnCours + " » au lieu de « " + lieu + " »");
        }

        // Au boss : la section entendue est `section`, le fondu est fini et la lumière a la teinte de cette section.
        static void VerifierLaSection(Scene s, int section)
        {
            if (s.ambiance.Section != section) throw new InvalidOperationException("l'ambiance est à la section " + s.ambiance.Section + " au lieu de " + section);
            long entendue = s.horloge.PlanDesSections.SectionEntendue(s.horloge.EchantillonsJoues);
            if (entendue != section) throw new InvalidOperationException("le morceau fait entendre la section " + entendue + " au lieu de " + section);
            if (s.ambiance.PartDuFondu != 1f) throw new InvalidOperationException("le fondu n'est pas fini : " + s.ambiance.PartDuFondu);
            var teintes = s.ambiance.reglages.teintesDesSections;
            var attendue = teintes[section];
            var vue = s.ambiance.lumiere.color;
            if (Mathf.Abs(vue.r - attendue.r) > TOLERANCE_DE_LA_TEINTE || Mathf.Abs(vue.g - attendue.g) > TOLERANCE_DE_LA_TEINTE
                || Mathf.Abs(vue.b - attendue.b) > TOLERANCE_DE_LA_TEINTE || Mathf.Abs(vue.a - attendue.a) > TOLERANCE_DE_LA_TEINTE)
                throw new InvalidOperationException("la lumière est " + vue + " au lieu de la teinte " + attendue + " de la section " + section);
        }

        static void VerifierLeCablage(Scene s)
        {
            var a = s.ambiance;
            if (a.reglages == null) throw new InvalidOperationException("l'ambiance n'a pas ses réglages");
            var fautes = a.reglages.Fautes();
            if (fautes.Count > 0) throw new InvalidOperationException("les réglages de l'ambiance sont incomplets : " + string.Join(" ; ", fautes));
            if (a.horloge != s.horloge || a.run != s.run || a.boss != s.boss || a.relance != s.relance)
                throw new InvalidOperationException("l'ambiance ne suit pas l'horloge, la run, le boss et la relance de la scène");
            if (a.lumiere == null) throw new InvalidOperationException("l'ambiance n'a pas de lumière");
            if (a.decorDesSalles == null) throw new InvalidOperationException("l'ambiance n'a pas de décor des salles dont les feux portent la lueur");
            if (a.decorDesSalles.RendusDesFeux.Count == 0) throw new InvalidOperationException("le décor des salles n'a posé aucun feu : la lueur ne bat sur rien");
            if (a.reglages.teintesDesSections == null || a.reglages.teintesDesSections.Length < 2) throw new InvalidOperationException("l'ambiance n'a pas une teinte pour le couplet et une pour le refrain");
            if (s.boss.horloge != s.horloge || s.boss.heros != s.heros || s.boss.salle != s.salle) throw new InvalidOperationException("le boss ne suit pas le héros, le morceau et la salle de la scène");
            if (s.salle.catalogue == null) throw new InvalidOperationException("la salle de la scène n'a pas de catalogue des ennemis");
            if (s.relance.run != s.run || s.relance.boss != s.boss) throw new InvalidOperationException("la relance ne clôt pas la run et le boss de la scène");
        }

        // ----- la vue -----

        // La caméra a la rotation de trois quarts de la scène, à `DISTANCE_M` de la cible : un point du demi-sol nord-est.
        static void PoserLaCamera(Camera camera)
        {
            var sol = RenduDuSol().bounds;
            var cible = new Vector3(sol.center.x + sol.extents.x * PART_DE_LA_CIBLE, sol.max.y, sol.center.z + sol.extents.z * PART_DE_LA_CIBLE);
            var regard = Quaternion.Euler(INCLINAISON, CAP, 0f);
            camera.transform.SetPositionAndRotation(cible + regard * new Vector3(0f, 0f, -DISTANCE_M), regard);
        }

        // La caméra a le même cap que la vue de trois quarts, moins plongeante, et vise le centre du sol à `DISTANCE_LARGE_M`.
        // `CameraDuHeros` recale son écart quand on la déplace : elle suit le héros depuis cette place.
        static void PoserLaCameraLarge(Camera camera)
        {
            var sol = RenduDuSol().bounds;
            var cible = new Vector3(sol.center.x, sol.max.y, sol.center.z);
            var regard = Quaternion.Euler(INCLINAISON_LARGE, CAP, 0f);
            camera.transform.SetPositionAndRotation(cible + regard * new Vector3(0f, 0f, -DISTANCE_LARGE_M), regard);
        }

        internal static Renderer RenduDuSol()
        {
            var objet = GameObject.Find("Sol");
            var rendu = objet != null ? objet.GetComponent<Renderer>() : null;
            if (rendu == null) throw new InvalidOperationException("la scène n'a pas de sol avec un rendu : son étendue n'est pas connue");
            return rendu;
        }

        // Le point d'écran de `point` pour la caméra, sur l'écran de la capture : x et y en parts de la largeur et de la hauteur
        // depuis le coin bas gauche, z la distance le long de l'axe de visée (nulle ou négative : derrière la caméra).
        internal static Vector3 Ecran(Camera camera, Vector3 point)
        {
            var projection = Matrix4x4.Perspective(camera.fieldOfView, (float)Capture.LARGEUR / Capture.HAUTEUR, camera.nearClipPlane, camera.farClipPlane);
            var clip = projection * camera.worldToCameraMatrix * new Vector4(point.x, point.y, point.z, 1);
            if (!(clip.w > 0)) return new Vector3(0, 0, clip.w);
            return new Vector3((clip.x / clip.w + 1) / 2, (clip.y / clip.w + 1) / 2, clip.w);
        }

        internal static bool SeVoit(Camera camera, Vector3 point)
        {
            var e = Ecran(camera, point);
            return e.z > 0 && e.x > MARGE_DE_L_IMAGE && e.x < 1 - MARGE_DE_L_IMAGE && e.y > MARGE_DE_L_IMAGE && e.y < 1 - MARGE_DE_L_IMAGE;
        }

        internal static void VerifierQueCelaSeVoit(Camera camera, string quoi, Vector3 point)
        {
            if (SeVoit(camera, point)) return;
            var e = Ecran(camera, point);
            throw new InvalidOperationException(quoi + " ne se voit pas : il est en (" + e.x.ToString("0.00") + ", " + e.y.ToString("0.00") + ") de l'image, à " + e.z.ToString("0.0") + " m de la caméra");
        }

        // La photo montre le héros, le témoin du danger, le boss quand il est là, et au moins un feu du décor, dont la lueur
        // bat ; le héros n'est pas tombé. La neige tombe, et le témoin porte la matière du danger.
        static void VerifierLaVue(Camera camera, Scene s)
        {
            if (s.heros.Tombe) throw new InvalidOperationException("le héros est tombé");
            foreach (var point in ScenarioBoss.PointsDUnCorps(s.heros.transform, s.heros.Corps)) VerifierQueCelaSeVoit(camera, "le héros", point);

            VerifierLeTemoinDansLImage(camera);
            VerifierLaNeigeEtLeTemoin(s);

            if (s.boss.Corps != null) VerifierQueCelaSeVoit(camera, "le boss", s.boss.Corps.transform.position);
            VerifierLeDecorDansLImage(camera, s);
        }

        // Le centre du témoin et ses quatre bords sont dans l'image.
        static void VerifierLeTemoinDansLImage(Camera camera)
        {
            if (temoin == null || !temoin.activeInHierarchy) throw new InvalidOperationException("le témoin de la zone du danger n'est plus dans la scène");
            var centre = temoin.transform.position;
            VerifierQueCelaSeVoit(camera, "le centre du témoin", centre);
            VerifierQueCelaSeVoit(camera, "le bord est du témoin", centre + Vector3.right * rayonDuTemoin);
            VerifierQueCelaSeVoit(camera, "le bord ouest du témoin", centre + Vector3.left * rayonDuTemoin);
            VerifierQueCelaSeVoit(camera, "le bord nord du témoin", centre + Vector3.forward * rayonDuTemoin);
            VerifierQueCelaSeVoit(camera, "le bord sud du témoin", centre + Vector3.back * rayonDuTemoin);
        }

        // Au moins `FEUX_AU_MOINS` rendus des feux du décor des salles, qui portent la lueur qui bat, sont dans l'image.
        static void VerifierLeDecorDansLImage(Camera camera, Scene s)
        {
            var feux = s.ambiance.decorDesSalles != null ? s.ambiance.decorDesSalles.RendusDesFeux : (IReadOnlyList<Renderer>)new Renderer[0];
            int vus = feux.Count(rendu => rendu != null && rendu.enabled && rendu.gameObject.activeInHierarchy && SeVoit(camera, rendu.bounds.center));
            if (vus < FEUX_AU_MOINS) throw new InvalidOperationException(vus + " feu(x) du décor dans l'image au lieu de " + FEUX_AU_MOINS + " au moins : la lueur du décor ne se verrait pas");
        }

        // La scène a exactement une neige, son système a des flocons en l'air (la neige du jeu a été préchauffée et simulée avant
        // le scénario : rien ne la relance ici), et le témoin dessine son contour et son remplissage avec la matière du danger du
        // catalogue.
        static void VerifierLaNeigeEtLeTemoin(Scene s)
        {
            var neiges = Object.FindObjectsByType<NeigeQuiTombe>(FindObjectsSortMode.None);
            if (neiges.Length != 1) throw new InvalidOperationException("la scène a " + neiges.Length + " neige(s) au lieu d'une");
            var systeme = neiges[0].Systeme;
            if (systeme == null) throw new InvalidOperationException("la neige n'a pas de système de flocons");
            if (systeme.particleCount == 0) throw new InvalidOperationException("la neige ne montre aucun flocon");

            if (temoin == null) throw new InvalidOperationException("le témoin de la zone du danger n'est plus dans la scène");
            var danger = s.salle.catalogue.matiereDuDanger;
            if (danger == null) throw new InvalidOperationException("le catalogue n'a pas de matière du danger");
            foreach (var nom in new[] { NOM_DU_CONTOUR, NOM_DU_REMPLISSAGE })
            {
                var enfant = temoin.transform.Find(nom);
                var rendu = enfant != null ? enfant.GetComponent<Renderer>() : null;
                if (rendu == null) throw new InvalidOperationException("le témoin n'a pas de rendu « " + nom + " »");
                if (rendu.sharedMaterial != danger)
                    throw new InvalidOperationException("le témoin ne porte pas la matière du danger : « " + nom + " » porte « " + (rendu.sharedMaterial != null ? rendu.sharedMaterial.name : "aucune matière") + " »");
            }
        }

        // La brume est allumée et linéaire ; le champ de neige est à la racine de la scène, rendu, avec la matière du sol ; le
        // point du champ vu au milieu du bord haut de l'image est plus profond, le long de l'axe de la caméra, que le début de la
        // brume : la photo montre la brume.
        static void VerifierLaBrumeEtLeChamp(Camera camera)
        {
            if (!RenderSettings.fog) throw new InvalidOperationException("la brume n'est pas allumée");
            if (RenderSettings.fogMode != UnityEngine.FogMode.Linear) throw new InvalidOperationException("la brume n'est pas linéaire : " + RenderSettings.fogMode);

            var solDeLaScene = RenduDuSol();
            var champ = solDeLaScene.gameObject.scene.GetRootGameObjects().FirstOrDefault(o => o.name == NOM_DU_CHAMP);
            if (champ == null) throw new InvalidOperationException("la scène n'a pas de « " + NOM_DU_CHAMP + " » à sa racine");
            var rendu = champ.GetComponent<Renderer>();
            if (rendu == null || !rendu.enabled || !champ.activeInHierarchy) throw new InvalidOperationException("le champ de neige n'est pas rendu");
            // Un enclos posé donne au sol sa matière à lui : le champ continue la neige d'hors de l'enclos.
            var poseur = Object.FindFirstObjectByType<PoseurDuDecor>();
            var matiereDuSol = poseur != null && poseur.sol == solDeLaScene ? poseur.MatiereDuSolHorsDeLEnclos : solDeLaScene.sharedMaterial;
            if (rendu.sharedMaterial != matiereDuSol) throw new InvalidOperationException("le champ de neige ne porte pas la matière du sol hors de l'enclos");

            // Le rayon du milieu du bord haut de l'image : l'axe de la caméra, relevé de la moitié du champ de vision.
            var depart = camera.transform.position;
            var rayon = Quaternion.AngleAxis(-camera.fieldOfView / 2f, camera.transform.right) * camera.transform.forward;
            var etendue = rendu.bounds;
            if (!(rayon.y < 0f) || !(depart.y > etendue.max.y)) throw new InvalidOperationException("la photo ne montre pas la brume : le haut de l'image ne touche pas le champ");
            var point = depart + rayon * ((etendue.max.y - depart.y) / rayon.y);
            if (point.x < etendue.min.x || point.x > etendue.max.x || point.z < etendue.min.z || point.z > etendue.max.z)
                throw new InvalidOperationException("la photo ne montre pas la brume : le haut de l'image sort du champ, en " + point);
            float profondeur = Vector3.Dot(point - depart, camera.transform.forward);
            if (!(profondeur > RenderSettings.fogStartDistance))
                throw new InvalidOperationException("la photo ne montre pas la brume : le haut de l'image est à " + profondeur.ToString("0.0") + " m de profondeur, la brume commence à " + RenderSettings.fogStartDistance.ToString("0.0") + " m");
        }

        // Le témoin, les quatre coins du sol et au moins un feu du décor sont dans l'image : la salle entière tient dans la vue.
        static void VerifierLaSalleEntiere(Camera camera, Scene s)
        {
            VerifierLeTemoinDansLImage(camera);
            var sol = RenduDuSol().bounds;
            VerifierQueCelaSeVoit(camera, "le coin sud-ouest du sol", new Vector3(sol.min.x, sol.max.y, sol.min.z));
            VerifierQueCelaSeVoit(camera, "le coin sud-est du sol", new Vector3(sol.max.x, sol.max.y, sol.min.z));
            VerifierQueCelaSeVoit(camera, "le coin nord-ouest du sol", new Vector3(sol.min.x, sol.max.y, sol.max.z));
            VerifierQueCelaSeVoit(camera, "le coin nord-est du sol", new Vector3(sol.max.x, sol.max.y, sol.max.z));
            VerifierLeDecorDansLImage(camera, s);
        }

        // ----- le témoin de la zone du danger -----

        // Pose au sol, à l'est du centre, un disque dessiné comme la zone d'un ennemi de contact : le contour et le remplissage de
        // ses maillages, à la hauteur de sa zone, avec la matière du danger du catalogue, le remplissage à moitié.
        static void PoserLeTemoin(Scene s)
        {
            var catalogue = s.salle.catalogue;
            var reglages = catalogue.Trouver(TYPE_DU_CONTACT);
            if (reglages == null) throw new InvalidOperationException("le catalogue ne connaît pas le type « " + TYPE_DU_CONTACT + " »");
            if (catalogue.matiereDuDanger == null) throw new InvalidOperationException("le catalogue n'a pas de matière du danger");
            if (reglages.formeDeLaZone != FormeDeLaZone.Disque) throw new InvalidOperationException("la zone de l'ennemi de contact n'est pas un disque");
            float exterieur = reglages.rayonDeLaZone;
            float interieur = exterieur - reglages.epaisseurDuContour;
            if (reglages.segmentsDeLaZone <= 0 || !(interieur > 0) || !(reglages.epaisseurDuContour > 0)) throw new InvalidOperationException("les réglages de la zone de l'ennemi de contact sont incohérents (segments, rayon, épaisseur)");
            if (temoin != null) Object.DestroyImmediate(temoin);

            var sol = RenduDuSol().bounds;
            temoin = new GameObject(NOM_DU_TEMOIN);
            temoin.transform.position = new Vector3(sol.center.x + DECALAGE_DU_TEMOIN_M, sol.max.y, sol.center.z);
            rayonDuTemoin = exterieur;
            Dessiner(temoin.transform, NOM_DU_CONTOUR, Maillage("FabriquerLeContour", reglages.segmentsDeLaZone, exterieur, interieur), reglages.hauteurDeLaZone, catalogue.matiereDuDanger);
            var remplissage = Dessiner(temoin.transform, NOM_DU_REMPLISSAGE, Maillage("FabriquerLeRemplissage", reglages.segmentsDeLaZone, exterieur), reglages.hauteurDeLaZone, catalogue.matiereDuDanger);
            remplissage.localScale = new Vector3(PART_REMPLIE_DU_TEMOIN, 1, PART_REMPLIE_DU_TEMOIN);
        }

        // Un enfant à la hauteur de la zone, avec son maillage et la matière du danger, sans ombre.
        static Transform Dessiner(Transform parent, string nom, Mesh maillage, float hauteur, Material matiere)
        {
            var objet = new GameObject(nom, typeof(MeshFilter), typeof(MeshRenderer));
            objet.transform.SetParent(parent, false);
            objet.transform.localPosition = new Vector3(0, hauteur, 0);
            objet.GetComponent<MeshFilter>().sharedMesh = maillage;
            var rendu = objet.GetComponent<MeshRenderer>();
            rendu.sharedMaterial = matiere;
            rendu.shadowCastingMode = ShadowCastingMode.Off;
            rendu.receiveShadows = false;
            return objet.transform;
        }

        // Les maillages de la zone du danger, fabriqués par ses méthodes statiques (internes à l'assembly du jeu) : le témoin
        // les dessine donc comme une vraie zone.
        static Mesh Maillage(string methode, params object[] arguments)
        {
            var fabrique = typeof(ZoneDuDanger).GetMethod(methode, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (fabrique == null) throw new InvalidOperationException("ZoneDuDanger n'a plus de méthode « " + methode + " »");
            var maillage = fabrique.Invoke(null, arguments) as Mesh;
            if (maillage == null || maillage.vertexCount == 0) throw new InvalidOperationException("ZoneDuDanger." + methode + " ne fabrique aucun maillage");
            return maillage;
        }

        // ----- la scène -----

        internal static Scene Retrouver() => new Scene
        {
            heros = Retrouver<ControleDuHeros>(),
            salle = Retrouver<ControleDeLaSalle>(),
            run = Retrouver<ControleDeLaRun>(),
            horloge = Retrouver<HorlogeDuMorceau>(),
            boss = Retrouver<ControleDuBoss>(),
            ambiance = Retrouver<AmbianceDeLArene>(),
            relance = Retrouver<Relance>(),
        };

        static T Retrouver<T>() where T : Object
        {
            var trouve = Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
